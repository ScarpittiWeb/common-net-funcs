using System.Diagnostics;
using System.Threading.Channels;

namespace CommonNetFuncs.Web.Api.TaskQueuing.EndpointQueue;
// Individual Endpoint Queue


/// <summary>
/// Processes tasks for a single endpoint in submission order.
/// </summary>
/// <remarks>
/// Disposal is non-blocking. Shutdown cancels the active task and any pending tasks, and managed
/// synchronization resources are released after the processing loop has stopped.
/// </remarks>
public class EndpointQueue : IDisposable
{
	private static readonly NLog.Logger logger = NLog.LogManager.GetCurrentClassLogger();

	private readonly Channel<QueuedTask> channel;
	private readonly ChannelWriter<QueuedTask> writer;
	private readonly ChannelReader<QueuedTask> reader;
	private readonly CancellationTokenSource cancellationTokenSource;
	private readonly Task processingTask;
	private readonly QueueStats stats;
	private readonly Queue<TimeSpan> processingTimes = new();
	private readonly Lock statsLock = new();
	private readonly int processTimeWindow;

	public string EndpointKey { get; }

	public QueueStats Stats => GetCurrentStats();

	public EndpointQueue(string endpointKey, BoundedChannelOptions boundedChannelOptions, int processTimeWindow = 1000)
	{
		EndpointKey = endpointKey;
		cancellationTokenSource = new CancellationTokenSource();

		channel = Channel.CreateBounded<QueuedTask>(boundedChannelOptions);
		writer = channel.Writer;
		reader = channel.Reader;

		this.processTimeWindow = processTimeWindow;
		stats = new QueueStats(endpointKey);

		// Start processing task

		processingTask = ProcessTasksAsync(cancellationTokenSource.Token);
	}

	public EndpointQueue(string endpointKey, UnboundedChannelOptions unboundedChannelOptions, int processTimeWindow = 1000)
	{
		EndpointKey = endpointKey;
		cancellationTokenSource = new CancellationTokenSource();

		channel = Channel.CreateUnbounded<QueuedTask>(unboundedChannelOptions);
		writer = channel.Writer;
		reader = channel.Reader;

		this.processTimeWindow = processTimeWindow;
		stats = new QueueStats(endpointKey);

		// Start processing task

		processingTask = ProcessTasksAsync(cancellationTokenSource.Token);
	}

	public async Task<T?> EnqueueAsync<T>(Func<CancellationToken, Task<T>> taskFunction, CancellationToken cancellationToken = default)
	{
		QueuedTask queuedTask = new(async ct => await taskFunction(ct).ConfigureAwait(false));
		try
		{
			await writer.WriteAsync(queuedTask, cancellationToken).ConfigureAwait(false);
		}
		catch (ChannelClosedException) when (disposed != 0)
		{
			queuedTask.CompletionSource.TrySetCanceled();
			throw new TaskCanceledException("The endpoint queue is shutting down.");
		}

		lock (statsLock)
		{
			stats.QueuedTasks++;
		}

		object? result = await queuedTask.CompletionSource.Task.ConfigureAwait(false);
		return (T?)result;
	}

	private async Task ProcessTasksAsync(CancellationToken cancellationToken)
	{
		try
		{
			await foreach (QueuedTask task in reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
			{
				Stopwatch stopwatch = Stopwatch.StartNew();

				try
				{
					logger.Debug("Processing task {TaskId} for endpoint {EndpointKey}", task.Id, EndpointKey);

					object? result = await task.TaskFunction(cancellationToken).ConfigureAwait(false);
					task.CompletionSource.SetResult(result);

					stopwatch.Stop();

					lock (statsLock)
					{
						stats.ProcessedTasks++;
						stats.LastProcessedAt = DateTime.UtcNow;
						processingTimes.Enqueue(stopwatch.Elapsed);

						// Keep only the last processTimeWindow processing times for average calculation
						if (processingTimes.Count > processTimeWindow)
						{
							processingTimes.Dequeue();
						}
					}

					logger.Debug("Completed task {TaskId} for endpoint {EndpointKey} in {Duration}ms", task.Id, EndpointKey, stopwatch.ElapsedMilliseconds);
				}
				catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
				{
					task.CompletionSource.TrySetCanceled(cancellationToken);
				}
				catch (Exception ex)
				{
					stopwatch.Stop();

					lock (statsLock)
					{
						stats.FailedTasks++;
					}

					logger.Error(ex, "Error processing task {TaskId} for endpoint {EndpointKey}", task.Id, EndpointKey);
					task.CompletionSource.SetException(ex);
				}
			}
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			// Expected during queue shutdown.
		}
	}

	private QueueStats GetCurrentStats()
	{
		lock (statsLock)
		{
			QueueStats currentStats = new(stats.EndpointKey)
			{
				QueuedTasks = stats.QueuedTasks,
				ProcessedTasks = stats.ProcessedTasks,
				FailedTasks = stats.FailedTasks,
				LastProcessedAt = stats.LastProcessedAt
			};

			// Queue<T> enumerates oldest -> newest, so the average is summed in the same order as before
			if (processingTimes.Count > 0)
			{
				currentStats.AverageProcessingTime = TimeSpan.FromMilliseconds(processingTimes.Average(static t => t.TotalMilliseconds));
			}

			return currentStats;
		}
	}

	private int disposed;
	private Task? disposalTask;

	/// <summary>
	/// Initiates a non-blocking shutdown and cancels active and pending tasks.
	/// </summary>
	public void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}

	protected virtual void Dispose(bool disposing)
	{
		if (Interlocked.Exchange(ref disposed, 1) != 0)
		{
			return;
		}

		if (disposing)
		{
			try
			{
				writer.TryComplete();
			}
			catch (Exception ex)
			{
				logger.Warn(ex, "Error completing channel writer for endpoint {EndpointKey}", EndpointKey);
			}

			try
			{
				cancellationTokenSource.Cancel();
			}
			catch (Exception ex)
			{
				logger.Warn(ex, "Error canceling endpoint queue processing for endpoint {EndpointKey}", EndpointKey);
			}

			CancelPendingTasks();
			disposalTask = CompleteDisposeAsync();
		}
	}

	private void CancelPendingTasks()
	{
		while (reader.TryRead(out QueuedTask? pendingTask))
		{
			pendingTask.CompletionSource.TrySetCanceled();
		}
	}

	private async Task CompleteDisposeAsync()
	{
		try
		{
			await processingTask.ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// Expected during shutdown.
		}
		catch (Exception ex)
		{
			logger.Warn(ex, "Error waiting for endpoint processing task to stop for endpoint {EndpointKey}", EndpointKey);
		}
		finally
		{
			CancelPendingTasks();
			cancellationTokenSource.Dispose();
		}
	}

	~EndpointQueue()
	{
		Dispose(false);
	}
}

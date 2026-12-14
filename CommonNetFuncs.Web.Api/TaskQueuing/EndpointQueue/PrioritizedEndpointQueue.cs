using CommonNetFuncs.Core;
using System.Diagnostics;
using ZLinq;

namespace CommonNetFuncs.Web.Api.TaskQueuing.EndpointQueue;

/// <summary>
/// Processes queued endpoint tasks in priority order.
/// </summary>
/// <remarks>
/// Disposal is non-blocking. Active and pending tasks receive cancellation, and synchronization
/// resources are released after the processing loop has stopped.
/// </remarks>
public class PrioritizedEndpointQueue : IDisposable
{
	private static readonly NLog.Logger logger = NLog.LogManager.GetCurrentClassLogger();

	private readonly PriorityQueue<PrioritizedQueuedTask, PrioritizedQueuedTask> priorityQueue = new();
	private readonly SemaphoreSlim queueSemaphore = new(1, 1);
	private readonly CancellationTokenSource cancellationTokenSource;
	private Task? processingTask;
	private readonly PrioritizedQueueStats stats;
	private readonly Dictionary<TaskPriority, Queue<TimeSpan>> processingTimesByPriority = new();
	private readonly Lock statsLock = new();
	private readonly ManualResetEventSlim newTaskEvent = new(false);
	private readonly int processTimeWindow;
	private volatile bool isShuttingDown;
	private readonly Lock taskStartLock = new();

	public string EndpointKey { get; }

	public PrioritizedQueueStats Stats => GetCurrentStats();

	public PrioritizedEndpointQueue(string endpointKey, int processTimeWindow = 1000)
	{
		EndpointKey = endpointKey;
		cancellationTokenSource = new CancellationTokenSource();

		this.processTimeWindow = processTimeWindow;
		stats = new PrioritizedQueueStats(endpointKey);

		// Initialize priority breakdown

		foreach (TaskPriority priority in Enum.GetValues<TaskPriority>())
		{
			stats.PriorityBreakdown[priority] = new PriorityStats();
			processingTimesByPriority[priority] = new Queue<TimeSpan>();
		}

		// Don't start processing task yet - it will be started lazily on first enqueue

	}

	public async Task<T?> EnqueueAsync<T>(Func<CancellationToken, Task<T>> taskFunction, int priority, TaskPriority priorityLevel, CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(isShuttingDown, this);

		// Ensure processing task is started

		EnsureProcessingTaskStarted();

		PrioritizedQueuedTask queuedTask = new(async ct => await taskFunction(ct).ConfigureAwait(false))
		{
			Priority = priority,
			PriorityLevel = priorityLevel,
		};

		using CancellationTokenSource enqueueCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, cancellationTokenSource.Token);
		await queueSemaphore.WaitAsync(enqueueCts.Token).ConfigureAwait(false);
		try
		{
			ObjectDisposedException.ThrowIf(isShuttingDown, this);
			priorityQueue.Enqueue(queuedTask, queuedTask);

			lock (statsLock)
			{
				stats.TotalQueuedTasks++;
				stats.PriorityBreakdown[priorityLevel].QueuedTasks++;
				stats.CurrentQueueDepth = priorityQueue.Count;
			}

			newTaskEvent.Set(); // Signal that a new task is available

		}
		finally
		{
			queueSemaphore.Release();
		}

		logger.Debug("Enqueued task {TaskId} with priority {Priority} ({PriorityLevel}) for endpoint {EndpointKey}", queuedTask.Id, priority, priorityLevel, EndpointKey);

		object? result = await queuedTask.CompletionSource.Task.ConfigureAwait(false);
		return (T?)result;
	}

	private void EnsureProcessingTaskStarted()
	{
		if (processingTask == null)
		{
			lock (taskStartLock)
			{
				processingTask ??= Task.Run(() => ProcessTasksAsync(cancellationTokenSource.Token), cancellationTokenSource.Token);
			}
		}
	}

	public virtual async Task<bool> CancelTasksByPriorityAsync(TaskPriority priority)
	{
		int cancelledCount = 0;

		await queueSemaphore.WaitAsync(cancellationTokenSource.Token).ConfigureAwait(false);
		try
		{
			List<PrioritizedQueuedTask> tasksToCancel = new();
			List<PrioritizedQueuedTask> tasksToKeep = new();

			// Extract all tasks

			while (priorityQueue.TryDequeue(out PrioritizedQueuedTask? task, out _))
			{
				if (task != null && task.PriorityLevel == priority && !task.IsCancelled)
				{
					tasksToCancel.Add(task);
				}
				else if (task != null)
				{
					tasksToKeep.Add(task);
				}
			}

			// Re-enqueue tasks we want to keep

			foreach (PrioritizedQueuedTask task in tasksToKeep)
			{
				priorityQueue.Enqueue(task, task);
			}

			// Cancel the tasks

			foreach (PrioritizedQueuedTask task in tasksToCancel)
			{
				await task.CancellationTokenSource.CancelAsync().ConfigureAwait(false);
				task.CompletionSource.SetCanceled(cancellationTokenSource.Token);
				cancelledCount++;
			}

			lock (statsLock)
			{
				stats.TotalCancelledTasks += cancelledCount;
				stats.PriorityBreakdown[priority].CancelledTasks += cancelledCount;
				stats.CurrentQueueDepth = priorityQueue.Count;
			}
		}
		finally
		{
			queueSemaphore.Release();
		}

		logger.Info("Cancelled {Count} tasks with priority {Priority} for endpoint {EndpointKey}", cancelledCount, priority, EndpointKey);

		return cancelledCount > 0;
	}

	private async Task ProcessTasksAsync(CancellationToken cancellationToken)
	{
		try
		{
			while (!cancellationToken.IsCancellationRequested && !isShuttingDown)
			{
				PrioritizedQueuedTask? currentTask = null;

				// Wait for tasks or cancellation

				await queueSemaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
				try
				{
					if (priorityQueue.TryDequeue(out currentTask, out _))
					{
						lock (statsLock)
						{
							stats.CurrentQueueDepth = priorityQueue.Count;
							stats.CurrentProcessingPriority = currentTask.PriorityLevel;
						}
					}
					else
					{
						lock (statsLock)
						{
							stats.CurrentProcessingPriority = null;
						}
					}
				}
				finally
				{
					queueSemaphore.Release();
				}

				if (currentTask == null)
				{
					// Check shutdown flag before waiting

					if (isShuttingDown)
					{
						break;
					}

					// No tasks available, wait for new tasks with a timeout to allow periodic shutdown checks

					try
					{
						newTaskEvent.Wait(100, cancellationToken); // 100ms timeout

						newTaskEvent.Reset();
					}
					catch (OperationCanceledException)
					{
						break;
					}
					catch (ObjectDisposedException)
					{
						// Resources disposed during shutdown

						break;
					}
					continue;
				}

				// Process the task

				Stopwatch stopwatch = Stopwatch.StartNew();

				try
				{
					if (currentTask.IsCancelled)
					{
						logger.Debug("Skipping cancelled task {TaskId} for endpoint {EndpointKey}", currentTask.Id, EndpointKey);
						// Set the completion source to cancelled so waiting callers don't hang

						currentTask.CompletionSource.TrySetCanceled(currentTask.CancellationTokenSource.Token);
						continue;
					}

					logger.Debug("Processing task {TaskId} with priority {Priority} ({PriorityLevel}) for endpoint {EndpointKey}",
						currentTask.Id, currentTask.Priority, currentTask.PriorityLevel, EndpointKey);

					using CancellationTokenSource combinedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, currentTask.CancellationTokenSource.Token);

					object? result = await currentTask.TaskFunction(combinedCts.Token).ConfigureAwait(false);
					currentTask.CompletionSource.SetResult(result);

					stopwatch.Stop();

					PrioritizedQueueStatsRecorder.RecordProcessedTask(stats, statsLock, processingTimesByPriority, processTimeWindow, currentTask.PriorityLevel, stopwatch.Elapsed);

					logger.Debug("Completed task {TaskId} with priority {Priority} for endpoint {EndpointKey} in {Duration}ms", currentTask.Id, currentTask.Priority, EndpointKey, stopwatch.ElapsedMilliseconds);
				}
				catch (OperationCanceledException cancelEx) when (currentTask.IsCancelled)
				{
					logger.Debug(cancelEx, "Task {TaskId} was cancelled for endpoint {EndpointKey}", currentTask.Id, EndpointKey);
					// Set the completion source to cancelled so waiting callers don't hang

					currentTask.CompletionSource.TrySetCanceled(currentTask.CancellationTokenSource.Token);
				}
				catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
				{
					currentTask.CompletionSource.TrySetCanceled(cancellationToken);
				}
				catch (Exception ex)
				{
					stopwatch.Stop();

					lock (statsLock)
					{
						stats.TotalFailedTasks++;
						stats.PriorityBreakdown[currentTask.PriorityLevel].FailedTasks++;
					}

					logger.Error(ex, "Error processing task {TaskId} with priority {Priority} for endpoint {EndpointKey}", currentTask.Id, currentTask.Priority, EndpointKey);
					currentTask.CompletionSource.SetException(ex);
				}
				finally
				{
					lock (statsLock)
					{
						stats.CurrentProcessingPriority = null;
					}
				}
			}
		}
		catch (OperationCanceledException)
		{
			// Expected when cancellation is requested

		}
		catch (ObjectDisposedException)
		{
			// Expected when resources are disposed during shutdown

		}
	}

	private PrioritizedQueueStats GetCurrentStats()
	{
		lock (statsLock)
		{
			PrioritizedQueueStats currentStats = new(stats.EndpointKey)
			{
				EndpointKey = stats.EndpointKey,
				TotalQueuedTasks = stats.TotalQueuedTasks,
				TotalProcessedTasks = stats.TotalProcessedTasks,
				TotalFailedTasks = stats.TotalFailedTasks,
				TotalCancelledTasks = stats.TotalCancelledTasks,
				LastProcessedAt = stats.LastProcessedAt,
				CurrentQueueDepth = stats.CurrentQueueDepth,
				CurrentProcessingPriority = stats.CurrentProcessingPriority,
				PriorityBreakdown = new Dictionary<TaskPriority, PriorityStats>()
			};

			// Calculate overall average processing time

			List<TimeSpan> allProcessingTimes = processingTimesByPriority.Values.AsValueEnumerable().SelectMany(static times => times).ToList();
			if (allProcessingTimes.AnyFast())
			{
				currentStats.AverageProcessingTime = TimeSpan.FromMilliseconds(allProcessingTimes.Average(static t => t.TotalMilliseconds));
			}

			// Copy priority breakdown with calculated averages

			foreach (KeyValuePair<TaskPriority, PriorityStats> kvp in stats.PriorityBreakdown)
			{
				PriorityStats priorityStats = new()
				{
					QueuedTasks = kvp.Value.QueuedTasks,
					ProcessedTasks = kvp.Value.ProcessedTasks,
					FailedTasks = kvp.Value.FailedTasks,
					CancelledTasks = kvp.Value.CancelledTasks,
					LastProcessedAt = kvp.Value.LastProcessedAt
				};

				Queue<TimeSpan> processingTimes = processingTimesByPriority[kvp.Key];
				if (processingTimes.Count > 0)
				{
					priorityStats.AverageProcessingTime = TimeSpan.FromMilliseconds(processingTimes.Average(static t => t.TotalMilliseconds));
				}

				currentStats.PriorityBreakdown[kvp.Key] = priorityStats;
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
			// Signal shutdown

			isShuttingDown = true;

			// Cancel and wake up the processing task

			try
			{
				cancellationTokenSource.Cancel();
				newTaskEvent.Set();
			}
			catch (ObjectDisposedException)
			{
				// Already disposed.
			}

			disposalTask = CompleteDisposeAsync();
		}
	}

	private async Task CompleteDisposeAsync()
	{
		try
		{
			await queueSemaphore.WaitAsync().ConfigureAwait(false);
			try
			{
				while (priorityQueue.TryDequeue(out PrioritizedQueuedTask? pendingTask, out _))
				{
					pendingTask.CancellationTokenSource.Cancel();
					pendingTask.CompletionSource.TrySetCanceled();
					pendingTask.CancellationTokenSource.Dispose();
				}
			}
			finally
			{
				queueSemaphore.Release();
			}

			if (processingTask != null)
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
					logger.Warn(ex, "Error waiting for prioritized endpoint processing task to stop for endpoint {EndpointKey}", EndpointKey);
				}
			}
		}
		finally
		{
			cancellationTokenSource.Dispose();
			newTaskEvent.Dispose();
			queueSemaphore.Dispose();
		}
	}

	~PrioritizedEndpointQueue()
	{
		Dispose(false);
	}
}

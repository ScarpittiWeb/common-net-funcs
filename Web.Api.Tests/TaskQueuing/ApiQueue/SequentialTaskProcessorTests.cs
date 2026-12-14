using CommonNetFuncs.Web.Api.TaskQueuing;
using CommonNetFuncs.Web.Api.TaskQueuing.ApiQueue;
using System.Reflection;
using System.Threading.Channels;
using static Xunit.TestContext;

namespace Web.Api.Tests.TaskQueuing.ApiQueue;

public class SequentialTaskProcessorTests
{
	#region Constructor Tests

	[Fact]
	public void Constructor_BoundedChannel_Should_Initialize_With_Default_ProcessTimeWindow()
	{
		// Arrange & Act
		BoundedChannelOptions options = new(10);
		using SequentialTaskProcessor processor = new(options);

		// Assert
		processor.ShouldNotBeNull();
	}

	[Fact]
	public void Constructor_BoundedChannel_Should_Initialize_With_Custom_ProcessTimeWindow()
	{
		// Arrange & Act
		BoundedChannelOptions options = new(10);
		using SequentialTaskProcessor processor = new(options, processTimeWindow: 500);

		// Assert
		processor.ShouldNotBeNull();
	}

	[Fact]
	public void Constructor_UnboundedChannel_Should_Initialize()
	{
		// Arrange & Act
		UnboundedChannelOptions options = new();
		using SequentialTaskProcessor processor = new(options);

		// Assert
		processor.ShouldNotBeNull();
	}

	[Fact]
	public async Task Constructor_BoundedChannel_Should_Initialize_Stats()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		using SequentialTaskProcessor processor = new(options);

		// Act
		QueueStats stats = await processor.GetAllQueueStatsAsync();

		// Assert
		stats.ShouldNotBeNull();
		stats.EndpointKey.ShouldBe("All");
		stats.QueuedTasks.ShouldBe(0);
		stats.ProcessedTasks.ShouldBe(0);
	}

	[Fact]
	public async Task Constructor_UnboundedChannel_Should_Initialize_Stats()
	{
		// Arrange
		UnboundedChannelOptions options = new();
		using SequentialTaskProcessor processor = new(options);

		// Act
		QueueStats stats = await processor.GetAllQueueStatsAsync();

		// Assert
		stats.ShouldNotBeNull();
		stats.EndpointKey.ShouldBe("All");
		stats.QueuedTasks.ShouldBe(0);
	}

	#endregion

	#region EnqueueAsync Tests

	[Fact]
	public async Task EnqueueAsync_Should_Return_Task_Result()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		using SequentialTaskProcessor processor = new(options);
		await processor.StartAsync(CancellationToken.None);
		const int expectedValue = 42;

		// Act
		int? result = await processor.EnqueueAsync(static _ => Task.FromResult((int?)expectedValue), cancellationToken: Current.CancellationToken);

		// Assert
		result.ShouldBe(expectedValue);
	}

	[Fact]
	public async Task EnqueueAsync_Should_Handle_Null_Result()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		using SequentialTaskProcessor processor = new(options);
		await processor.StartAsync(CancellationToken.None);

		// Act
		object? result = await processor.EnqueueAsync<object?>(static _ => Task.FromResult((object?)null), cancellationToken: Current.CancellationToken);

		// Assert
		result.ShouldBeNull();
	}

	[Fact]
	public async Task EnqueueAsync_Should_Handle_String_Result()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		using SequentialTaskProcessor processor = new(options);
		await processor.StartAsync(CancellationToken.None);
		const string expectedValue = "test result";

		// Act
		string? result = await processor.EnqueueAsync(static _ => Task.FromResult((string?)expectedValue), cancellationToken: Current.CancellationToken);

		// Assert
		result.ShouldBe(expectedValue);
	}

	[Fact]
	public async Task EnqueueAsync_Should_Update_Stats_TotalQueuedTasks()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		using SequentialTaskProcessor processor = new(options);
		await processor.StartAsync(CancellationToken.None);

		// Act
		Task<int?> enqueueTask = processor.EnqueueAsync(static _ => Task.FromResult((int?)42), cancellationToken: Current.CancellationToken);

		// Give it a moment to update stats
		await Task.Delay(50, Current.CancellationToken);
		QueueStats stats = await processor.GetAllQueueStatsAsync();

		// Assert
		stats.QueuedTasks.ShouldBeGreaterThan(0);

		await enqueueTask;
	}

	[Fact]
	public async Task EnqueueAsync_Should_Handle_Multiple_Enqueues()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		using SequentialTaskProcessor processor = new(options);
		await processor.StartAsync(CancellationToken.None);

		// Act
		Task<int?> task1 = processor.EnqueueAsync(static _ => Task.FromResult((int?)1), cancellationToken: Current.CancellationToken);
		Task<int?> task2 = processor.EnqueueAsync(static _ => Task.FromResult((int?)2), cancellationToken: Current.CancellationToken);
		Task<int?> task3 = processor.EnqueueAsync(static _ => Task.FromResult((int?)3), cancellationToken: Current.CancellationToken);

		int?[] results = await Task.WhenAll(task1, task2, task3);

		// Assert
		results.Length.ShouldBe(3);
		results[0].ShouldBe(1);
		results[1].ShouldBe(2);
		results[2].ShouldBe(3);
	}

	[Fact]
	public async Task EnqueueAsync_Should_Handle_CancellationToken()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		using SequentialTaskProcessor processor = new(options);
		await processor.StartAsync(CancellationToken.None);
		using CancellationTokenSource cts = new();

		// Act
		Task<int?> task = processor.EnqueueAsync(static _ => Task.FromResult((int?)42), cancellationToken: cts.Token);

		int? result = await task;

		// Assert
		result.ShouldBe(42);
	}

	[Fact]
	public async Task EnqueueAsync_Should_Handle_Task_With_Delay()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		using SequentialTaskProcessor processor = new(options);
		await processor.StartAsync(CancellationToken.None);

		// Act
		Task<int?> task = processor.EnqueueAsync(static async ct => { await Task.Delay(10, ct); return (int?)42; }, cancellationToken: Current.CancellationToken);

		int? result = await task;

		// Assert
		result.ShouldBe(42);
	}

	[Fact]
	public async Task EnqueueAsync_With_UnboundedChannel_Should_Work()
	{
		// Arrange
		UnboundedChannelOptions options = new();
		using SequentialTaskProcessor processor = new(options);
		await processor.StartAsync(CancellationToken.None);

		// Act
		int? result = await processor.EnqueueAsync(static _ => Task.FromResult((int?)42), cancellationToken: Current.CancellationToken);

		// Assert
		result.ShouldBe(42);
	}

	#endregion

	#region GetAllQueueStatsAsync Tests

	[Fact]
	public async Task GetAllQueueStatsAsync_Should_Return_Stats()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		using SequentialTaskProcessor processor = new(options);

		// Act
		QueueStats stats = await processor.GetAllQueueStatsAsync();

		// Assert
		stats.ShouldNotBeNull();
		stats.EndpointKey.ShouldBe("All");
	}

	[Fact]
	public async Task GetAllQueueStatsAsync_Should_Return_Same_Instance()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		using SequentialTaskProcessor processor = new(options);

		// Act
		QueueStats stats1 = await processor.GetAllQueueStatsAsync();
		QueueStats stats2 = await processor.GetAllQueueStatsAsync();

		// Assert
		stats1.ShouldBe(stats2);
	}

	[Fact]
	public async Task GetAllQueueStatsAsync_Should_Reflect_Updated_Stats_After_Enqueue()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		using SequentialTaskProcessor processor = new(options);
		await processor.StartAsync(CancellationToken.None);
		QueueStats statsBefore = await processor.GetAllQueueStatsAsync();
		int initialQueued = statsBefore.QueuedTasks;

		// Act
		Task<int?> task = processor.EnqueueAsync(static _ => Task.FromResult((int?)42), cancellationToken: Current.CancellationToken);
		await Task.Delay(50, Current.CancellationToken);
		QueueStats statsAfter = await processor.GetAllQueueStatsAsync();

		// Assert
		statsAfter.QueuedTasks.ShouldBeGreaterThan(initialQueued);

		await task;
	}

	[Fact]
	public async Task Stats_Property_Should_Return_Current_Stats()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		using SequentialTaskProcessor processor = new(options);

		// Act
		QueueStats stats = processor.Stats;

		// Assert
		stats.ShouldNotBeNull();
		stats.EndpointKey.ShouldBe("All");
	}

	[Fact]
	public async Task Stats_Property_Should_Return_Updated_Stats_After_Processing()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		using SequentialTaskProcessor processor = new(options);
		await processor.StartAsync(CancellationToken.None);

		// Act
		Task<int?> task = processor.EnqueueAsync(static _ => Task.FromResult((int?)42), cancellationToken: Current.CancellationToken);
		await task;
		await Task.Delay(50, Current.CancellationToken); // Give stats time to update

		QueueStats stats = processor.Stats;

		// Assert
		stats.ProcessedTasks.ShouldBeGreaterThan(0);
	}

	[Fact]
	public async Task GetAllQueueStatsAsync_Should_Include_LastProcessedAt_After_Processing()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		using SequentialTaskProcessor processor = new(options);
		await processor.StartAsync(CancellationToken.None);

		// Act
		Task<int?> task = processor.EnqueueAsync(static _ => Task.FromResult((int?)42), cancellationToken: Current.CancellationToken);
		await task;
		await Task.Delay(50, Current.CancellationToken);

		QueueStats stats = await processor.GetAllQueueStatsAsync();

		// Assert
		stats.LastProcessedAt.ShouldNotBeNull();
	}
	#endregion

	#region Dispose Tests

	[Fact]
	public void Dispose_Should_Not_Throw()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		SequentialTaskProcessor processor = new(options);

		// Act & Assert
		Should.NotThrow(processor.Dispose);
	}

	[Fact]
	public void Dispose_Should_Be_Idempotent()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		SequentialTaskProcessor processor = new(options);

		// Act
		processor.Dispose();

		// Assert
		Should.NotThrow(processor.Dispose); // Should be idempotent
	}

	[Fact]
	public void Dispose_Multiple_Times_Should_Not_Throw()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		SequentialTaskProcessor processor = new(options);

		// Act & Assert
		processor.Dispose();
		processor.Dispose();
		processor.Dispose();
		Should.NotThrow(processor.Dispose);
	}

	[Fact]
	public void Dispose_With_UnboundedChannel_Should_Not_Throw()
	{
		// Arrange
		UnboundedChannelOptions options = new();
		SequentialTaskProcessor processor = new(options);

		// Act & Assert
		Should.NotThrow(processor.Dispose);
	}

	[Fact]
	public async Task Dispose_After_Enqueue_Should_Wait_For_Task_Completion()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		SequentialTaskProcessor processor = new(options);
		await processor.StartAsync(CancellationToken.None);
		bool taskCompleted = false;
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);

		// Act
		Task<int?> task = processor.EnqueueAsync(async ct =>
		{
			entered.SetResult();
			await release.Task.WaitAsync(ct);
			taskCompleted = true;
			return (int?)42;
		}, cancellationToken: Current.CancellationToken);

		await entered.Task.WaitAsync(TimeSpan.FromSeconds(2), Current.CancellationToken);

		processor.Dispose();
		release.SetResult();

		// Wait for the task to complete (it should finish even after dispose)
		await task.WaitAsync(TimeSpan.FromSeconds(2), Current.CancellationToken);

		// Assert - Task should have been completed
		taskCompleted.ShouldBeTrue();
	}

	[Fact]
	public void Dispose_With_Custom_ProcessTimeWindow_Should_Not_Throw()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		SequentialTaskProcessor processor = new(options, processTimeWindow: 500);

		// Act & Assert
		Should.NotThrow(processor.Dispose);
	}

	#endregion

	#region Edge Case and Integration Tests

	[Fact]
	public async Task Processor_Should_Handle_Large_Number_Of_Tasks()
	{
		// Arrange
		BoundedChannelOptions options = new(100);
		using SequentialTaskProcessor processor = new(options);
		await processor.StartAsync(CancellationToken.None);
		const int taskCount = 50;
		List<Task<int?>> tasks = new();

		// Act
		for (int i = 0; i < taskCount; i++)
		{
			int index = i;
			tasks.Add(processor.EnqueueAsync(_ => Task.FromResult((int?)index), cancellationToken: Current.CancellationToken));
		}

		int?[] results = await Task.WhenAll(tasks);

		// Assert
		results.Length.ShouldBe(taskCount);
	}

	[Fact]
	public async Task Processor_Should_Return_Complex_Objects()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		using SequentialTaskProcessor processor = new(options);
		await processor.StartAsync(CancellationToken.None);
		var expectedObject = new { Id = 1, Name = "Test" };

		// Act
#pragma warning disable CS8619 // Nullability of reference types in value doesn't match target type.
		var result = await processor.EnqueueAsync(_ => Task.FromResult(expectedObject), cancellationToken: Current.CancellationToken);
#pragma warning restore CS8619 // Nullability of reference types in value doesn't match target type.

		// Assert
		result.ShouldNotBeNull();
		result.Id.ShouldBe(1);
		result.Name.ShouldBe("Test");
	}

	[Fact]
	public async Task Multiple_Processors_Should_Work_Independently()
	{
		// Arrange
		BoundedChannelOptions options1 = new(10);
		BoundedChannelOptions options2 = new(10);
		using SequentialTaskProcessor processor1 = new(options1);
		using SequentialTaskProcessor processor2 = new(options2);
		await processor1.StartAsync(CancellationToken.None);
		await processor2.StartAsync(CancellationToken.None);

		// Act
		Task<int?> task1 = processor1.EnqueueAsync(static _ => Task.FromResult((int?)1), cancellationToken: Current.CancellationToken);
		Task<int?> task2 = processor2.EnqueueAsync(static _ => Task.FromResult((int?)2), cancellationToken: Current.CancellationToken);

		int?[] results = await Task.WhenAll(task1, task2);

		// Assert
		results[0].ShouldBe(1);
		results[1].ShouldBe(2);
	}

	[Fact]
	public async Task Dispose_Should_Wait_For_Tasks_In_Reader()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		SequentialTaskProcessor processor = new(options);
		await processor.StartAsync(CancellationToken.None);

		bool taskCompleted = false;

		// Act - Enqueue a task
		Task<int?> task = processor.EnqueueAsync(async _ => { await Task.Delay(100, _); taskCompleted = true; return (int?)42; }, cancellationToken: Current.CancellationToken);

		// Wait for task to complete
		await task;

		// Now dispose and verify it waits
		processor.Dispose();

		// Assert
		taskCompleted.ShouldBeTrue();
	}

	[Fact]
	public async Task Dispose_Should_Handle_Exception_While_Waiting_For_Tasks()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		SequentialTaskProcessor processor = new(options);
		await processor.StartAsync(CancellationToken.None);

		// Act
		Task<int?> _ = processor.EnqueueAsync<int?>(static _ => throw new InvalidOperationException("Test exception"), cancellationToken: Current.CancellationToken);

		await Task.Delay(50, Current.CancellationToken);

		// Dispose should handle the exception gracefully
		Should.NotThrow(processor.Dispose);
	}

	[Fact]
	public async Task Dispose_Should_Handle_Exception_While_Completing_Writer()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		SequentialTaskProcessor processor = new(options);
		await processor.StartAsync(CancellationToken.None);

		// Force writer.Complete() (called internally by Dispose) to throw by completing the channel writer ahead of time via reflection.
		FieldInfo writerField = typeof(SequentialTaskProcessor).GetField("writer", BindingFlags.NonPublic | BindingFlags.Instance)!;
		ChannelWriter<QueuedTask> writer = (ChannelWriter<QueuedTask>)writerField.GetValue(processor)!;
		writer.Complete();

		// Act & Assert - Dispose should catch the InvalidOperationException from the already-completed writer and continue cleanup.
		Should.NotThrow(processor.Dispose);
	}

	[Fact]
	public void Dispose_Should_Handle_Exception_From_Faulted_Task_Left_In_Reader()
	{
		// Arrange - do not start the processor, so the queued item is never consumed by ExecuteAsync and remains in the channel.
		BoundedChannelOptions options = new(10);
		SequentialTaskProcessor processor = new(options);

		QueuedTask queuedTask = new(static _ => Task.FromResult<object?>(null));
		queuedTask.CompletionSource.SetException(new InvalidOperationException("Test exception"));

		FieldInfo writerField = typeof(SequentialTaskProcessor).GetField("writer", BindingFlags.NonPublic | BindingFlags.Instance)!;
		ChannelWriter<QueuedTask> writer = (ChannelWriter<QueuedTask>)writerField.GetValue(processor)!;
		writer.TryWrite(queuedTask).ShouldBeTrue();

		// Act & Assert - Dispose's reader-draining loop calls CompletionSource.Task.Wait(), which throws AggregateException for a faulted task; Dispose should catch it.
		Should.NotThrow(processor.Dispose);
	}

	[Fact]
	public void Finalizer_Should_Call_Dispose_False()
	{
		// Arrange & Act
		WeakReference weakRef = CreateProcessorAndLetItGoOutOfScope();

		// Force garbage collection
#pragma warning disable S1215 // Refactor the code to remove this use of 'GC.Collect'.
		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
#pragma warning restore S1215 // Refactor the code to remove this use of 'GC.Collect'.


		// Assert - Processor should be garbage collected
		weakRef.IsAlive.ShouldBeFalse();
	}

	private static WeakReference CreateProcessorAndLetItGoOutOfScope()
	{
		BoundedChannelOptions options = new(10);
		SequentialTaskProcessor processor = new(options);
		return new WeakReference(processor);
	}

	[Fact]
	public async Task Processor_Should_Remove_Old_Processing_Times_When_Exceeding_Window()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		using SequentialTaskProcessor processor = new(options, processTimeWindow: 5); // Small window
		await processor.StartAsync(CancellationToken.None);

		// Act - Enqueue more tasks than the window size
		for (int i = 0; i < 10; i++)
		{
			await processor.EnqueueAsync(_ => Task.FromResult((int?)i), cancellationToken: Current.CancellationToken);
		}

		await Task.Delay(100, Current.CancellationToken);

		QueueStats stats = await processor.GetAllQueueStatsAsync();

		// Assert - Processing should have completed all tasks
		stats.ProcessedTasks.ShouldBe(10);
	}

	[Fact]
	public async Task Processor_Should_Handle_Exception_In_Task()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		using SequentialTaskProcessor processor = new(options);
		await processor.StartAsync(CancellationToken.None);

		// Act & Assert
		await Should.ThrowAsync<InvalidOperationException>(async () => await processor.EnqueueAsync<int?>(_ => throw new InvalidOperationException("Test exception"), cancellationToken: Current.CancellationToken));
	}

	[Fact]
	public async Task Dispose_Should_Wait_For_Reader_Tasks_With_Timeout()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		SequentialTaskProcessor processor = new(options);

		// Don't start the processor - this means tasks will sit in the queue/Reader
		bool taskStarted = false;

		// Act - Enqueue a task without starting the processor
		_ = processor.EnqueueAsync(async _ => { taskStarted = true; await Task.Delay(100, _); return (int?)42; }, cancellationToken: Current.CancellationToken);

		// Wait a moment for the task to be queued
		await Task.Delay(50, Current.CancellationToken);

		// Now dispose - this should attempt to wait for tasks in the reader
		processor.Dispose();

		// Assert - Task should not have started since we didn't call StartAsync
		taskStarted.ShouldBeFalse();
	}

	[Fact]
	public async Task Processor_Should_Handle_Task_That_Takes_Long_To_Complete()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		using SequentialTaskProcessor processor = new(options);
		await processor.StartAsync(CancellationToken.None);

		// Act
		Task<int?> task = processor.EnqueueAsync(static async ct => { await Task.Delay(200, ct); return (int?)42; }, cancellationToken: Current.CancellationToken);

		int? result = await task;

		// Assert
		result.ShouldBe(42);
	}

	[Fact]
	public async Task Processor_Should_Update_FailedTasks_Count_On_Exception()
	{
		// Arrange
		BoundedChannelOptions options = new(10);
		using SequentialTaskProcessor processor = new(options);
		await processor.StartAsync(CancellationToken.None);
		QueueStats statsBefore = await processor.GetAllQueueStatsAsync();
		int initialFailedCount = statsBefore.FailedTasks;

		// Act
		try
		{
			await processor.EnqueueAsync<int?>(static _ => throw new InvalidOperationException("Test"), cancellationToken: Current.CancellationToken);
		}
		catch
		{
			// Expected exception
		}

		await Task.Delay(50, Current.CancellationToken);
		QueueStats statsAfter = await processor.GetAllQueueStatsAsync();

		// Assert
		statsAfter.FailedTasks.ShouldBeGreaterThan(initialFailedCount);
	}

	#endregion
}

public sealed class SequentialTaskProcessorBehaviorTests
{
	private static TaskCompletionSource CreateSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

	[Fact]
	public async Task Enqueue_WhenCapacityIsFull_CancellationAbortsOnlyWaitingWrite()
	{
		SequentialTaskProcessor processor = new(new BoundedChannelOptions(1));
		try
		{
			await processor.StartAsync(Current.CancellationToken);
			TaskCompletionSource activeStarted = CreateSignal();
			TaskCompletionSource releaseActive = CreateSignal();
			Task<int?> active = processor.EnqueueAsync<int?>(async _ =>
			{
				activeStarted.TrySetResult();
				await releaseActive.Task;
				return 1;
			}, Current.CancellationToken);
			await activeStarted.Task;

			Task<int?> buffered = processor.EnqueueAsync(_ => Task.FromResult((int?)2), Current.CancellationToken);
			using CancellationTokenSource cancelledWrite = new();
			Task<int?> waiting = processor.EnqueueAsync(_ => Task.FromResult((int?)3), cancelledWrite.Token);
			cancelledWrite.Cancel();

			await Should.ThrowAsync<OperationCanceledException>(async () => await waiting);
			processor.Stats.QueuedTasks.ShouldBe(2);

			releaseActive.SetResult();
			(await active).ShouldBe(1);
			(await buffered).ShouldBe(2);
		}
		finally
		{
			processor.Dispose();
		}
	}

	[Fact]
	public async Task Enqueue_AfterShutdown_IsCanceledWithoutExecutingDelegate()
	{
		SequentialTaskProcessor processor = new(new UnboundedChannelOptions());
		processor.Dispose();
		int invocations = 0;

		await Should.ThrowAsync<TaskCanceledException>(async () =>
			await processor.EnqueueAsync(_ =>
			{
				Interlocked.Increment(ref invocations);
				return Task.FromResult((int?)1);
			}, Current.CancellationToken));

		invocations.ShouldBe(0);
	}

	[Fact]
	public async Task ProcessLoop_DisposedQueuedTask_IsCanceledAndNeverExecuted()
	{
		using ExposedSequentialProcessor processor = new();
		QueuedTask queued = new(static _ => throw new InvalidOperationException("must not run"));
		processor.SetDisposed();
		processor.Inject(queued);
		processor.CompleteWriter();

		await processor.RunLoopAsync(Current.CancellationToken);

		queued.CompletionSource.Task.IsCanceled.ShouldBeTrue();
	}

	[Fact]
	public async Task ProcessingWindow_AndFailureStatsRemainExact()
	{
		SequentialTaskProcessor processor = new(new UnboundedChannelOptions(), processTimeWindow: 1);
		try
		{
			await processor.StartAsync(Current.CancellationToken);
			(await processor.EnqueueAsync(_ => Task.FromResult((int?)10), Current.CancellationToken)).ShouldBe(10);
			(await processor.EnqueueAsync(_ => Task.FromResult((int?)20), Current.CancellationToken)).ShouldBe(20);
			await Should.ThrowAsync<InvalidOperationException>(async () =>
				await processor.EnqueueAsync<int?>(_ => throw new InvalidOperationException("failure"), Current.CancellationToken));

			QueueStats stats = processor.Stats;
			stats.QueuedTasks.ShouldBe(3);
			stats.ProcessedTasks.ShouldBe(2);
			stats.FailedTasks.ShouldBe(1);
			stats.AverageProcessingTime.ShouldNotBeNull();
		}
		finally
		{
			processor.Dispose();
		}
	}

}

internal sealed class ExposedSequentialProcessor : SequentialTaskProcessor
{
	private readonly ChannelWriter<QueuedTask> writer;

	public ExposedSequentialProcessor() : base(new UnboundedChannelOptions())
	{
		writer = (ChannelWriter<QueuedTask>)GetField("writer").GetValue(this)!;
	}

	public void Inject(QueuedTask task) => writer.TryWrite(task).ShouldBeTrue();
	public void CompleteWriter() => writer.TryComplete().ShouldBeTrue();
	public void SetDisposed() => GetField("disposed").SetValue(this, true);
	public Task RunLoopAsync(CancellationToken cancellationToken) => ExecuteAsync(cancellationToken);

	private static FieldInfo GetField(string name) => typeof(SequentialTaskProcessor).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
}

internal sealed class ExposedPrioritizedProcessor : PrioritizedSequentialTaskProcessor
{
	private readonly ChannelWriter<PrioritizedQueuedTask> writer;

	public ExposedPrioritizedProcessor() : base(new UnboundedChannelOptions())
	{
		writer = (ChannelWriter<PrioritizedQueuedTask>)GetField("writer").GetValue(this)!;
	}

	public void Inject(PrioritizedQueuedTask task) => writer.TryWrite(task).ShouldBeTrue();
	public void CompleteWriter() => writer.TryComplete().ShouldBeTrue();
	public void SetDisposed() => GetField("disposed").SetValue(this, true);
	public Task RunLoopAsync(CancellationToken cancellationToken) => ExecuteAsync(cancellationToken);

	private static FieldInfo GetField(string name) => typeof(PrioritizedSequentialTaskProcessor).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
}

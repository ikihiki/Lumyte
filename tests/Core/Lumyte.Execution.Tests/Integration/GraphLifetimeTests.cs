using Xunit;

namespace Lumyte.Execution.Tests;

/// <summary>Checks graph lifetime accounting independently of workers and retained results.</summary>
public sealed partial class GraphLifetimeTests
{
    /// <summary>Canceling queued and dormant work cannot finish shutdown while a range handler is running.</summary>
    /// <param name="cancelRun">Whether cancellation is requested before shutdown.</param>
    /// <returns>The completed lifetime check.</returns>
    [Trait("Execution", "Integration")]
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ShutdownWaitsForRunningRangeAfterCancellationAsync(bool cancelRun)
    {
        using var release = new ManualResetEventSlim();
        var module = new BlockingRangeModule(release);
        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Dedicated, CpuExecutionMode.ThreadPool, 2, new ExecutionOptions());
        CompletedResult.Read(runtime.StartAsync());
        var builder = new JobGraphBuilder<int>();
        builder.Add("WaitingOwner", module.OwnerWork);
        JobNodeId range = builder.AddRange("Range", module.Range, 1);
        JobNodeId dependent = builder.Add("Dependent", module.CpuWork);
        builder.DependsOn(dependent, range);
        int input = 0;
        Assert.True(runtime.Schedule(builder.Build(), in input, out JobRun? run) == CommandEnqueueStatus.Accepted);
        Task? stop = null;
        try
        {
            await module.Started.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await module.OtherChunkFinished.Task.WaitAsync(TimeSpan.FromSeconds(30));
            if (cancelRun)
            {
                run!.RequestCancel();
            }

            await runtime.Bind(module.CpuWork).ExecuteAsync(input).AsTask().WaitAsync(TimeSpan.FromSeconds(30));
            stop = runtime.StopAsync(ShutdownMode.CancelPending).AsTask();
            Assert.False(run!.IsCompleted);
            Assert.False(stop.IsCompleted);
            Assert.False(module.Stopped.Task.IsCompleted);
        }
        finally
        {
            release.Set();
            stop ??= runtime.StopAsync(ShutdownMode.CancelPending).AsTask();
            await stop.WaitAsync(TimeSpan.FromSeconds(30));
        }

        Assert.True(run!.IsCompleted);
        Assert.Throws<OperationCanceledException>(() => run.ThrowIfFailed());
        Assert.Equal(1, module.CpuExecutions);
        Assert.Equal(0, module.OwnerExecutions);
        Assert.True(module.Stopped.Task.IsCompletedSuccessfully);
        Assert.Equal(ExecutionStatus.Stopped, runtime.Status);
        run.Dispose();
    }
}

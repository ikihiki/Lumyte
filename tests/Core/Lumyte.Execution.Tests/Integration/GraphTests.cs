using Xunit;

namespace Lumyte.Execution.Tests;

/// <summary>Checks dependency ordering, bounded propagation, range parallelism, and owner delivery.</summary>
public sealed partial class GraphTests
{
    /// <summary>Range workers claim disjoint chunks and stay within CPU concurrency.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void ThreadPoolRangesRunInParallelWithinLimit()
    {
        var module = new GraphModule();
        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Dedicated, CpuExecutionMode.ThreadPool, 2, new ExecutionOptions());
        CompletedResult.Read(runtime.StartAsync());
        module.Gate!.Open();
        var data = new GraphData(512) { SlowRange = true };
        var input = new GraphInput(data);
        Assert.True(runtime.Schedule(Build(module), in input, out JobRun? run) == CommandEnqueueStatus.Accepted);
        PumpUntil(runtime, module, () => run!.IsCompleted);
        run!.ThrowIfFailed();
        Assert.Equal(Enumerable.Range(1, 512), data.Values);
        Assert.InRange(module.Peak, 1, 2);
        Assert.NotEqual(Environment.CurrentManagedThreadId, data.ApplyThread);
        run.Dispose();
        Stop(runtime, module);
    }

    /// <summary>A waiting owner does not occupy the sole CPU slot.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void OwnerGateWaitDoesNotBlockIndependentCpuCommand()
    {
        var module = new GraphModule();
        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.ThreadPool, 1, new ExecutionOptions());
        CompletedResult.Read(runtime.StartAsync());
        var input = new GraphInput(new GraphData(10));
        Assert.True(runtime.Schedule(Build(module), in input, out JobRun? run) == CommandEnqueueStatus.Accepted);
        ValueTask<Unit> independent = runtime.Bind(module.Prepare).ExecuteAsync(input);
        PumpUntil(runtime, module, () => independent.IsCompleted);
        CompletedResult.Read(independent);
        Assert.False(run!.IsCompleted);
        module.Gate!.Open();
        PumpUntil(runtime, module, () => run.IsCompleted);
        run.ThrowIfFailed();
        run.Dispose();
        Stop(runtime, module);
    }

    /// <summary>Checks the same contract using actual worker execution.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void MultipleRangesWithDifferentChunkSizesCompleteExactlyOnceThreadPool()
        => MultipleRangesWithDifferentChunkSizesCompleteExactlyOnce(CpuExecutionMode.ThreadPool);

    /// <summary>Token cancellation wakes gate-blocked CPU work without executing its handler on Host.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void CancellationWakesGatedThreadPoolCommand()
    {
        var module = new GraphModule { GatedCpu = true };
        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.ThreadPool, 1, new ExecutionOptions());
        CompletedResult.Read(runtime.StartAsync());
        var data = new GraphData(1);
        var input = new GraphInput(data);
        using var cancellation = new CancellationTokenSource();
        ValueTask<Unit> result = runtime.Bind(module.Prepare).ExecuteAsync(input, cancellation.Token);
        Assert.False(result.IsCompleted);
        cancellation.Cancel();
        Assert.True(SpinWait.SpinUntil(() => result.IsCompleted, TimeSpan.FromSeconds(5)));
        Assert.Throws<OperationCanceledException>(() => CompletedResult.Read(result));
        Assert.Empty(data.Events);
        Stop(runtime, module);
    }
}

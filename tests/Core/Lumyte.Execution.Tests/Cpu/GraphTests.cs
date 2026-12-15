using Xunit;

namespace Lumyte.Execution.Tests;

/// <summary>Checks dependency ordering, bounded propagation, range parallelism, and owner delivery.</summary>
public sealed partial class GraphTests
{
    /// <summary>Cooperative graph chunks and owner work advance within a caller-supplied budget.</summary>
    [Fact]
    public void CooperativeGraphProducesRangeThenAppliesOnHost()
    {
        var module = new GraphModule();
        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.Cooperative, 1, new ExecutionOptions());
        CompletedResult.Read(runtime.StartAsync());
        module.Gate!.Open();
        JobGraph<GraphInput> graph = Build(module);
        var data = new GraphData(31);
        var input = new GraphInput(data);
        Assert.True(runtime.Schedule(graph, in input, out JobRun? run) == CommandEnqueueStatus.Accepted);
        Assert.Equal(1, runtime.PumpJobs(1, TimeSpan.FromSeconds(1)));
        Assert.False(run!.IsCompleted);
        PumpUntil(runtime, module, () => run.IsCompleted);
        run.ThrowIfFailed();
        Assert.Equal(496, data.Total);
        Assert.Equal(Environment.CurrentManagedThreadId, data.ApplyThread);
        Assert.Equal("prepare", data.Events.First());
        Assert.Equal("apply", data.Events.Last());
        run.Dispose();
        Stop(runtime, module);
    }

    /// <summary>A predecessor failure suppresses dependent chunks and owner side effects.</summary>
    [Fact]
    public void FailureSuppressesDependentNodes()
    {
        var module = new GraphModule();
        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.Cooperative, 1, new ExecutionOptions());
        CompletedResult.Read(runtime.StartAsync());
        module.Gate!.Open();
        var data = new GraphData(20) { FailPrepare = true };
        var input = new GraphInput(data);
        Assert.True(runtime.Schedule(Build(module), in input, out JobRun? run) == CommandEnqueueStatus.Accepted);
        PumpUntil(runtime, module, () => run!.IsCompleted);
        Assert.Throws<InvalidOperationException>(() => run!.ThrowIfFailed());
        Assert.Empty(data.Events);
        run!.Dispose();
        Stop(runtime, module);
    }

    /// <summary>Cancellation handles dormant nodes and completes after bounded propagation.</summary>
    [Fact]
    public void CancelBeforeAnyNodeSuppressesAllSideEffects()
    {
        var module = new GraphModule();
        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.Cooperative, 1, new ExecutionOptions());
        CompletedResult.Read(runtime.StartAsync());
        var data = new GraphData(20);
        var input = new GraphInput(data);
        Assert.True(runtime.Schedule(Build(module), in input, out JobRun? run) == CommandEnqueueStatus.Accepted);
        run!.RequestCancel();
        PumpUntil(runtime, module, () => run.IsCompleted);
        Assert.Throws<OperationCanceledException>(() => run.ThrowIfFailed());
        Assert.Empty(data.Events);
        run.Dispose();
        Stop(runtime, module);
    }

    /// <summary>Empty ranges succeed without callbacks and reusable graphs accept a new context.</summary>
    [Fact]
    public void ZeroLengthRangesAndGraphReuseAreSupported()
    {
        var module = new GraphModule();
        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.Cooperative, 1, new ExecutionOptions());
        CompletedResult.Read(runtime.StartAsync());
        module.Gate!.Open();
        JobGraph<GraphInput> graph = Build(module);
        foreach (int length in new[] { 0, 3 })
        {
            var data = new GraphData(length);
            var input = new GraphInput(data);
            Assert.True(runtime.Schedule(graph, in input, out JobRun? run) == CommandEnqueueStatus.Accepted);
            PumpUntil(runtime, module, () => run!.IsCompleted);
            run!.ThrowIfFailed();
            Assert.Equal(length * (length + 1) / 2, data.Total);
            if (length == 0)
            {
                Assert.DoesNotContain("range", data.Events);
            }

            run.Dispose();
        }

        Stop(runtime, module);
    }

    /// <summary>Adjacent ranges with different worker counts retain independent claims across graph reuse.</summary>
    [Fact]
    public void MultipleRangesWithDifferentChunkSizesCompleteExactlyOnceCooperative()
        => MultipleRangesWithDifferentChunkSizesCompleteExactlyOnce(CpuExecutionMode.Cooperative);

    /// <summary>Cycles, cross-builder nodes, and empty graphs fail before submission.</summary>
    [Fact]
    public void InvalidGraphDefinitionsAreRejected()
    {
        var module = new GraphModule();
        _ = new ExecutionRuntime([module]);
        var builder = new JobGraphBuilder<GraphInput>();
        Assert.Throws<InvalidOperationException>(() => builder.Build());
        JobNodeId a = builder.Add("a", module.Prepare);
        JobNodeId b = builder.Add("b", module.Apply);
        builder.DependsOn(a, b);
        builder.DependsOn(b, a);
        Assert.Throws<InvalidOperationException>(() => builder.Build());
        var other = new JobGraphBuilder<GraphInput>();
        JobNodeId c = other.Add("c", module.Prepare);
        Assert.Throws<ArgumentException>(() => builder.DependsOn(a, c));
    }
}

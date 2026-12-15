using Xunit;

namespace Lumyte.Execution.Tests;

/// <summary>Checks graph lifetime accounting independently of workers and retained results.</summary>
public sealed partial class GraphLifetimeTests
{
    /// <summary>Graph capacity remains reserved until disposal, but shutdown only waits for execution.</summary>
    [Fact]
    public void CompletedRunRetainsCapacityWithoutBlockingShutdown()
    {
        var module = new GraphModule();
        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.Cooperative, 1, new ExecutionOptions { MaxCommands = 1 });
        CompletedResult.Read(runtime.StartAsync());
        var builder = new JobGraphBuilder<GraphInput>();
        builder.AddRange("Range", module.Range, 1);
        JobGraph<GraphInput> graph = builder.Build();
        var input = new GraphInput(new GraphData(3));
        CommandPort<GraphInput, Unit> port = runtime.Bind(module.Prepare);
        Assert.True(runtime.Schedule(graph, in input, out JobRun? first) == CommandEnqueueStatus.Accepted);
        PumpUntil(runtime, module, () => first!.IsCompleted);
        first!.ThrowIfFailed();
        Assert.Equal(CommandEnqueueStatus.QueueFull, port.Enqueue(in input, out _, default));
        Assert.False(runtime.Schedule(graph, in input, out _) == CommandEnqueueStatus.Accepted);

        first.Dispose();
        ValueTask<Unit> command = port.ExecuteAsync(input);
        PumpUntil(runtime, module, () => command.IsCompleted);
        CompletedResult.Read(command);
        Assert.True(runtime.Schedule(graph, in input, out JobRun? retained) == CommandEnqueueStatus.Accepted);
        PumpUntil(runtime, module, () => retained!.IsCompleted);
        Task stop = runtime.StopAsync(ShutdownMode.Drain).AsTask();
        PumpUntil(runtime, module, () => stop.IsCompleted);
        CompletedResult.Read(stop);
        Assert.Equal(ExecutionStatus.Stopped, runtime.Status);
        retained!.ThrowIfFailed();
        retained.Dispose();
    }

    /// <summary>Bounded host pumping drains mixed graph outcomes and ordinary commands exactly once.</summary>
    [Fact]
    public void BoundedHostPumpDrainsMixedGraphsAndCommands()
    {
        var module = new GraphModule();
        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.Cooperative, 1, new ExecutionOptions());
        CompletedResult.Read(runtime.StartAsync());
        module.Gate!.Open();
        var builder = new JobGraphBuilder<GraphInput>();
        JobNodeId prepare = builder.Add("Prepare", module.Prepare);
        JobNodeId range = builder.AddRange("Range", module.Range, 1);
        JobNodeId apply = builder.Add("Apply", module.Apply);
        builder.DependsOn(range, prepare);
        builder.DependsOn(apply, range);
        JobGraph<GraphInput> graph = builder.Build();
        GraphData[] data = [new(5), new(0), new(3) { FailPrepare = true }, new(3)];
        var runs = new JobRun[data.Length];
        for (int i = 0; i < data.Length; i++)
        {
            var input = new GraphInput(data[i]);
            Assert.True(runtime.Schedule(graph, in input, out JobRun? run) == CommandEnqueueStatus.Accepted);
            runs[i] = run!;
        }

        runs[3].RequestCancel();
        var independent = new GraphData(0);
        ValueTask<Unit> command = runtime.Bind(module.Prepare).ExecuteAsync(new GraphInput(independent));
        Task stop = runtime.StopAsync(ShutdownMode.Drain).AsTask();
        Assert.False(stop.IsCompleted);
        PumpUntil(runtime, module, () => stop.IsCompleted);
        CompletedResult.Read(stop);
        CompletedResult.Read(command);
        Assert.All(runs, run => Assert.True(run.IsCompleted));
        runs[0].ThrowIfFailed();
        runs[1].ThrowIfFailed();
        Assert.Throws<InvalidOperationException>(() => runs[2].ThrowIfFailed());
        Assert.Throws<OperationCanceledException>(() => runs[3].ThrowIfFailed());
        Assert.Equal(15, data[0].Total);
        Assert.Equal(["prepare", "apply"], data[1].Events);
        Assert.Empty(data[2].Events);
        Assert.Empty(data[3].Events);
        Assert.Equal(["prepare"], independent.Events);
        Assert.Equal(ExecutionStatus.Stopped, runtime.Status);
        foreach (JobRun run in runs)
        {
            run.Dispose();
        }
    }
}

using Xunit;

namespace Lumyte.Execution.Tests;

/// <summary>Checks worker admission and completion accounting under concurrent execution.</summary>
public sealed partial class SchedulingTests
{
    /// <summary>A new CPU command uses an available worker while earlier work is still executing.</summary>
    /// <returns>The completed concurrency check.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task NewCpuCommandUsesAvailableConcurrencyAsync()
    {
        using var release = new ManualResetEventSlim();
        var module = new CpuModule(release);
        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.ThreadPool, 2, new ExecutionOptions());
        CompletedResult.Read(runtime.StartAsync());
        CommandPort<int, int> port = runtime.Bind(module.Work);
        Task<int> first = port.ExecuteAsync(1).AsTask();
        try
        {
            await module.FirstStarted.Task.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Equal(2, await port.ExecuteAsync(2).AsTask().WaitAsync(TimeSpan.FromSeconds(30)));
            Assert.False(first.IsCompleted);
        }
        finally
        {
            release.Set();
            await first.WaitAsync(TimeSpan.FromSeconds(30));
            await runtime.StopAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30));
        }
    }

    /// <summary>Repeated range requeues finish exactly once and leave shutdown able to drain.</summary>
    /// <returns>The completed shutdown check.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task RequeuedRangesCompleteBeforeShutdownAsync()
    {
        var module = new GraphModule();
        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.ThreadPool, 16, new ExecutionOptions());
        CompletedResult.Read(runtime.StartAsync());
        var builder = new JobGraphBuilder<GraphInput>();
        builder.AddRange("Range", module.Range, 1);
        JobGraph<GraphInput> graph = builder.Build();
        for (int iteration = 0; iteration < 512; iteration++)
        {
            var data = new GraphData(128);
            var input = new GraphInput(data);
            Assert.True(runtime.Schedule(graph, in input, out JobRun? run) == CommandEnqueueStatus.Accepted);
            using (run)
            {
                await run!.Completion.WaitAsync(TimeSpan.FromSeconds(30));
                Assert.Equal(Enumerable.Range(1, 128), data.Values);
                Assert.Equal(128, data.Events.Count);
            }
        }

        await runtime.StopAsync(ShutdownMode.Drain).AsTask().WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(ExecutionStatus.Stopped, runtime.Status);
    }
}

using System.Diagnostics;
using Xunit;

namespace Lumyte.Execution.Tests;

/// <summary>Checks dependency ordering, bounded propagation, range parallelism, and owner delivery.</summary>
public sealed partial class GraphTests
{
    private static void MultipleRangesWithDifferentChunkSizesCompleteExactlyOnce(CpuExecutionMode mode)
    {
        var module = new GraphModule();
        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, mode, mode == CpuExecutionMode.Cooperative ? 1 : 3, new ExecutionOptions());
        CompletedResult.Read(runtime.StartAsync());
        module.Gate!.Open();
        var builder = new JobGraphBuilder<GraphInput>();
        JobNodeId previous = builder.Add("Prepare", module.Prepare);
        foreach (int chunkSize in new[] { 1, 8, 64 })
        {
            JobNodeId range = builder.AddRange($"Range{chunkSize}", module.Range, chunkSize);
            builder.DependsOn(range, previous);
            previous = range;
        }

        JobNodeId apply = builder.Add("Apply", module.Apply);
        builder.DependsOn(apply, previous);
        JobGraph<GraphInput> graph = builder.Build();
        foreach (int length in new[] { 0, 1, 17 })
        {
            var data = new GraphData(length);
            var input = new GraphInput(data);
            Assert.True(runtime.Schedule(graph, in input, out JobRun? run) == CommandEnqueueStatus.Accepted);
            PumpUntil(runtime, module, () => run!.IsCompleted);
            run!.ThrowIfFailed();
            Assert.Equal(length * (length + 1) / 2, data.Total);
            Assert.Equal(length + ((length + 7) / 8) + ((length + 63) / 64), data.Events.Count(value => value == "range"));
            Assert.Equal("prepare", data.Events.First());
            Assert.Equal("apply", data.Events.Last());
            run.Dispose();
        }

        Stop(runtime, module);
    }

    private static JobGraph<GraphInput> Build(GraphModule module)
    {
        var builder = new JobGraphBuilder<GraphInput>();
        JobNodeId prepare = builder.Add("Prepare", module.Prepare);
        JobNodeId range = builder.AddRange("Range", module.Range, 8);
        JobNodeId apply = builder.Add("Apply", module.Apply);
        builder.DependsOn(range, prepare);
        builder.DependsOn(apply, range);
        return builder.Build();
    }

    private static void Stop(ExecutionRuntime runtime, GraphModule module)
    {
        Task stop = runtime.StopAsync().AsTask();
        PumpUntil(runtime, module, () => stop.IsCompleted);
        CompletedResult.Read(stop);
    }

    private static void PumpUntil(ExecutionRuntime runtime, GraphModule module, Func<bool> done)
    {
        long start = Stopwatch.GetTimestamp();
        while (!done())
        {
            runtime.PumpHostLifecycle(8, TimeSpan.FromMilliseconds(2));
            runtime.PumpJobs(8, TimeSpan.FromMilliseconds(2));
            if (!module.Phase.Equals(default(PhaseKey)))
            {
                runtime.RunHostPhase(module.Phase, 8, TimeSpan.FromMilliseconds(2));
            }

            if (Stopwatch.GetElapsedTime(start) > TimeSpan.FromSeconds(10))
            {
                throw new TimeoutException("Graph did not complete.");
            }

            Thread.Sleep(1);
        }
    }
}

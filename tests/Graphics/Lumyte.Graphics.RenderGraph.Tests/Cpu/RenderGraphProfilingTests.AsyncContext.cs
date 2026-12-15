using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks graph profiling follows suspended execution rather than physical threads.</summary>
public sealed partial class RenderGraphProfilingTests
{
    /// <summary>Checks suspended concurrent runs, counters, pass ancestry and cleanup on both physical threads.</summary>
    /// <param name="outcome">Zero succeeds, one faults and two cancels.</param>
    /// <returns>The completed deterministic cross-thread profiling checks.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task SuspendedRecordScopesFollowExecutionContextAsync(int outcome)
    {
        using var listener = new Capture(0x1F);
        var first = new SuspendedProfileRun(outcome);
        var second = new SuspendedProfileRun(outcome);
        first.Start();
        second.Start();
        await Task.WhenAll(first.Entered.Task, second.Entered.Task);
        first.Release();
        second.Release();
        ProfileObservation[] observed = await Task.WhenAll(first.Finished.Task, second.Finished.Task);
        first.Join();
        second.Join();
        foreach (ProfileObservation item in observed)
        {
            Assert.Null(item.InfrastructureError);
            Assert.NotEqual(item.OriginThread, item.PreparationThread);
            Assert.Same(item.Outer, item.OriginParentWhileSuspended);
            Assert.Same(item.Outer, item.OriginParentAfterCompletion);
            Assert.Null(item.OriginAfterOuterDispose);
            Assert.Null(item.ReleaseThreadAfterCompletion);
            Assert.Equal(outcome == 2, item.Canceled);
            Assert.Equal(outcome == 1, item.Error is InvalidOperationException);
            Assert.Equal(outcome == 2, item.Error is OperationCanceledException);
            Entry root = Assert.Single(listener.Entries, entry => entry.Id == 4 && entry.Guid("graphRunId") == item.RunId && entry.Number("operation") == 2);
            long span = root.Number("rootSpanId");
            Assert.Contains(listener.Entries, entry => entry.Id == 2 && entry.Number("spanId") == span && entry.Number("outcome") == (outcome == 1 ? 2 : outcome == 2 ? 1 : 0));
            Entry nested = Assert.Single(listener.Entries, entry => entry.Id == 1 && entry.Guid("profileRunId") == item.ProfileId && entry.Number("stage") == 7 && entry.Number("parentSpanId") == span);
            Assert.Contains(listener.Entries, entry => entry.Id == 3 && entry.Number("spanId") == nested.Number("spanId") && entry.Number("counterId") == 12 && entry.Number("value") == 3);
            if (outcome == 0)
            {
                Assert.Contains(listener.Entries, entry => entry.Id == 5 && entry.Guid("profileRunId") == item.ProfileId && entry.Number("parentSpanId") == span);
                Assert.Contains(listener.Entries, entry => entry.Id == 3 && entry.Number("spanId") == span && entry.Number("counterId") == 8 && entry.Number("value") == 1);
            }

            Assert.All(listener.Entries.Where(entry => entry.Id is 1 or 2 or 3 or 5 or 6 && entry.Guid("profileRunId") == item.ProfileId), entry => Assert.Equal(item.FrameId, entry.Number("frameId")));
        }

        Assert.NotEqual(observed[0].ProfileId, observed[1].ProfileId);
        Assert.Null(GraphicsPipelineProfiling.Log.BeginChild(7));
    }

    /// <summary>Checks enabled child work aggregates shared root counters without cross-task races.</summary>
    /// <returns>The completed parallel counter check.</returns>
    [Fact]
    public async Task ParallelChildrenAccumulateRootCountersAsync()
    {
        using var listener = new Capture(0x1F);
        var profileId = Guid.NewGuid();
        long span;
        using (GraphicsPipelineProfiling.ProfileScope root = GraphicsPipelineProfiling.Log.Begin(5, default, profileId, 912)!)
        {
            span = root.SpanId;
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Task[] work = Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
            {
                await gate.Task;
                using GraphicsPipelineProfiling.ProfileScope? child = GraphicsPipelineProfiling.Log.BeginChild(6);
                for (int index = 0; index < 1000; index++)
                {
                    GraphicsPipelineProfiling.Count(11);
                }

                child?.Complete();
            })).ToArray();
            gate.SetResult();
            await Task.WhenAll(work);
            root.Complete();
        }

        Assert.Contains(listener.Entries, entry => entry.Id == 3 && entry.Number("spanId") == span && entry.Number("counterId") == 11 && entry.Number("value") == 4000);
        Assert.Equal(4, listener.Entries.Count(entry => entry.Id == 1 && entry.Number("stage") == 6 && entry.Number("parentSpanId") == span));
    }

    /// <summary>Checks disabled begin, child and counter calls allocate nothing after provider initialization.</summary>
    [Fact]
    public void DisabledProfilingFastPathDoesNotAllocate()
    {
        GraphicsPipelineProfiling log = GraphicsPipelineProfiling.Log;
        Assert.False(log.HasMeasurements);
        _ = log.Begin(5, default, Guid.Empty, 0);
        _ = log.BeginChild(7);
        GraphicsPipelineProfiling.Count(11);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int index = 0; index < 1000; index++)
        {
            _ = log.Begin(5, default, Guid.Empty, 0);
            _ = log.BeginChild(7);
            GraphicsPipelineProfiling.Count(11);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    /// <summary>Checks closing an outer scope cannot evict a still-live child or resurrect the outer scope.</summary>
    [Fact]
    public void OutOfOrderAndDoubleDisposalPreserveLiveScope()
    {
        using var listener = new Capture(0x1F);
        using GraphicsPipelineProfiling.ProfileScope outer = GraphicsPipelineProfiling.Log.Begin(5, default, Guid.NewGuid(), 71)!;
        using GraphicsPipelineProfiling.ProfileScope child = GraphicsPipelineProfiling.Log.Begin(7, default, Guid.NewGuid(), 72)!;
        outer.Dispose();
        Assert.Equal(child.ProfileRunId, GraphicsPipelineProfiling.CurrentRunId);
        Assert.Equal(72, GraphicsPipelineProfiling.CurrentFrameId);
        using (GraphicsPipelineProfiling.ProfileScope? probe = GraphicsPipelineProfiling.Log.BeginChild(6))
        {
            Assert.NotNull(probe);
            Assert.Same(child, probe.Parent);
        }

        outer.Dispose();
        Assert.Equal(child.ProfileRunId, GraphicsPipelineProfiling.CurrentRunId);
        GraphicsPipelineProfiling.Count(11, 5);
        child.Dispose();
        Assert.Equal(Guid.Empty, GraphicsPipelineProfiling.CurrentRunId);
        Assert.Equal(0, GraphicsPipelineProfiling.CurrentFrameId);
        Assert.Null(GraphicsPipelineProfiling.Log.BeginChild(6));
        Assert.Single(listener.Entries, entry => entry.Id == 2 && entry.Number("spanId") == outer.SpanId);
        Assert.Single(listener.Entries, entry => entry.Id == 2 && entry.Number("spanId") == child.SpanId);
        Assert.Contains(listener.Entries, entry => entry.Id == 3 && entry.Number("spanId") == child.SpanId && entry.Number("counterId") == 11 && entry.Number("value") == 5);
    }

    /// <summary>Checks counter traversal and restoration skip a disposed middle scope.</summary>
    [Fact]
    public void DisposedMiddleScopeCannotReceiveCountersOrBecomeParent()
    {
        using var listener = new Capture(0x1F);
        using GraphicsPipelineProfiling.ProfileScope root = GraphicsPipelineProfiling.Log.Begin(5, default, Guid.NewGuid(), 81)!;
        using GraphicsPipelineProfiling.ProfileScope middle = GraphicsPipelineProfiling.Log.BeginChild(7)!;
        using GraphicsPipelineProfiling.ProfileScope leaf = GraphicsPipelineProfiling.Log.BeginChild(6)!;
        middle.Dispose();
        using (GraphicsPipelineProfiling.ProfileScope? probe = GraphicsPipelineProfiling.Log.BeginChild(6))
        {
            Assert.NotNull(probe);
            Assert.Same(leaf, probe.Parent);
        }

        GraphicsPipelineProfiling.Count(11, 9);
        leaf.Dispose();
        middle.Dispose();
        using (GraphicsPipelineProfiling.ProfileScope? probe = GraphicsPipelineProfiling.Log.BeginChild(6))
        {
            Assert.NotNull(probe);
            Assert.Same(root, probe.Parent);
        }

        root.Dispose();
        Assert.Contains(listener.Entries, entry => entry.Id == 3 && entry.Number("spanId") == root.SpanId && entry.Number("counterId") == 11 && entry.Number("value") == 9);
        Assert.DoesNotContain(listener.Entries, entry => entry.Id == 3 && entry.Number("spanId") == middle.SpanId);
        Assert.Null(GraphicsPipelineProfiling.Log.BeginChild(6));
    }

    /// <summary>Checks captured execution contexts cannot attach later work to completed intervals.</summary>
    /// <returns>The completed gated context captures.</returns>
    [Fact]
    public async Task CapturedCompletedAncestorsAreSkippedAsync()
    {
        using var listener = new Capture(0x1F);
        using GraphicsPipelineProfiling.ProfileScope root = GraphicsPipelineProfiling.Log.Begin(5, default, Guid.NewGuid(), 91)!;
        using GraphicsPipelineProfiling.ProfileScope middle = GraphicsPipelineProfiling.Log.Begin(7, default, Guid.NewGuid(), 92)!;
        var firstGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = Task.Run(async () =>
        {
            await firstGate.Task;
            Assert.Equal(root.ProfileRunId, GraphicsPipelineProfiling.CurrentRunId);
            Assert.Equal(root.FrameId, GraphicsPipelineProfiling.CurrentFrameId);
            using GraphicsPipelineProfiling.ProfileScope? child = GraphicsPipelineProfiling.Log.BeginChild(6);
            Assert.NotNull(child);
            Assert.Same(root, child.Parent);
            GraphicsPipelineProfiling.Count(11, 2);
        });
        middle.Dispose();
        firstGate.SetResult();
        await first;
        var secondGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = Task.Run(async () =>
        {
            await secondGate.Task;
            Assert.Equal(Guid.Empty, GraphicsPipelineProfiling.CurrentRunId);
            Assert.Equal(0, GraphicsPipelineProfiling.CurrentFrameId);
            Assert.Null(GraphicsPipelineProfiling.Log.BeginChild(6));
            GraphicsPipelineProfiling.Count(11, 100);
            using GraphicsPipelineProfiling.ProfileScope fresh = GraphicsPipelineProfiling.Log.Begin(7, default, Guid.NewGuid(), 93)!;
            Assert.Null(fresh.Parent);
            Assert.Equal(0, fresh.ParentSpanId);
            root.Dispose();
            using GraphicsPipelineProfiling.ProfileScope? child = GraphicsPipelineProfiling.Log.BeginChild(6);
            Assert.NotNull(child);
            Assert.Same(fresh, child.Parent);
        });
        root.Dispose();
        secondGate.SetResult();
        await second;
        Assert.Single(listener.Entries, entry => entry.Id == 2 && entry.Number("spanId") == root.SpanId);
        Assert.Contains(listener.Entries, entry => entry.Id == 3 && entry.Number("spanId") == root.SpanId && entry.Number("counterId") == 11 && entry.Number("value") == 2);
        Assert.DoesNotContain(listener.Entries, entry => entry.Id == 3 && entry.Number("spanId") == middle.SpanId);
        Assert.Equal(Guid.Empty, GraphicsPipelineProfiling.CurrentRunId);
        Assert.Null(GraphicsPipelineProfiling.Log.BeginChild(6));
    }
}

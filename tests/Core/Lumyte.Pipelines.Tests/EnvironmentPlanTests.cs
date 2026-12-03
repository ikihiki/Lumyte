using Xunit;

namespace Lumyte.Pipelines.Tests;

/// <summary>Typed plan boundaries receive environments without application-specific plan logic.</summary>
public sealed class EnvironmentPlanTests
{
    /// <summary>The boundary receives its parent and executes a child plan with a distinct typed environment.</summary>
    /// <returns>The verification task.</returns>
    [Fact]
    public async Task BoundaryReceivesParentAndChildPlanReceivesDerivedEnvironmentAsync()
    {
        var template = new TemplateOwner();
        int[] boundaries = [1];
        using var parent = new CompiledPipelinePlan<Environment>(template.Metadata, boundaries);
        boundaries[0] = 0;
        var root = new Environment("root");
        var executor = new Executor();
        await parent.ExecuteAsync(executor, root);
        Assert.Equal(["root:0", "enter:root:1", "child:0", "root:2"], executor.Trace);
        await Assert.ThrowsAsync<InvalidOperationException>(() => parent.ExecuteAsync(executor, root).AsTask());
    }

    /// <summary>Invalid or duplicate boundary indices fail construction.</summary>
    [Fact]
    public void BoundaryIndicesAreValidated()
    {
        var template = new TemplateOwner();
        Assert.Throws<ArgumentException>(() => new CompiledPipelinePlan<Environment>(template.Metadata, [-1]));
        Assert.Throws<ArgumentException>(() => new CompiledPipelinePlan<Environment>(template.Metadata, [3]));
        Assert.Throws<ArgumentException>(() => new CompiledPipelinePlan<Environment>(template.Metadata, [1, 1]));
    }

    /// <summary>The parent's completion waits for the boundary's actual notification.</summary>
    /// <returns>The verification task.</returns>
    [Fact]
    public async Task PendingBoundaryDelaysParentAndDisposalAsync()
    {
        var template = new TemplateOwner();
        using var parent = new CompiledPipelinePlan<Environment>(template.Metadata, [1]);
        var executor = new Executor { Hold = true };
        ValueTask work = parent.ExecuteAsync(executor, new Environment("root"));
        Assert.False(work.IsCompleted);
        Assert.Throws<InvalidOperationException>(parent.Dispose);
        Assert.Equal(["root:0", "enter:root:1"], executor.Trace);
        Assert.True(executor.Pending.TryComplete());
        Assert.False(executor.Pending.TryComplete());
        await work;
        Assert.Equal("root:2", executor.Trace[^1]);
    }

    /// <summary>Cancellation suppresses the successor but cannot abandon an admitted boundary.</summary>
    /// <returns>The verification task.</returns>
    [Fact]
    public async Task CanceledBoundaryStillDrainsAsync()
    {
        var template = new TemplateOwner();
        using var parent = new CompiledPipelinePlan<Environment>(template.Metadata, [1]);
        using var cancellation = new CancellationTokenSource();
        var executor = new Executor { Hold = true };
        ValueTask work = parent.ExecuteAsync(executor, new Environment("root"), cancellation.Token);
        cancellation.Cancel();
        Assert.False(work.IsCompleted);
        Assert.True(executor.Pending.TryComplete());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work.AsTask());
        Assert.Equal(["root:0", "enter:root:1"], executor.Trace);
    }

    /// <summary>A faulted OCE at boundary completion remains the original fault.</summary>
    /// <returns>The verification task.</returns>
    [Fact]
    public async Task BoundaryFaultRetainsOriginalExceptionAsync()
    {
        var template = new TemplateOwner();
        using var parent = new CompiledPipelinePlan<Environment>(template.Metadata, [1]);
        var executor = new Executor { Hold = true };
        ValueTask work = parent.ExecuteAsync(executor, new Environment("root"));
        var error = new OperationCanceledException("handler fault");
        Assert.True(executor.Pending.TryFail(error));
        Assert.False(work.IsCanceled);
        Assert.Same(error, await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work.AsTask()));
        Assert.Equal(["root:0", "enter:root:1"], executor.Trace);
    }

    private sealed record Environment(string Name);

    private sealed class Executor : IPipelineEnvironmentExecutor<Environment>
    {
        internal List<string> Trace { get; } = [];

        internal bool Hold { get; init; }

        internal PipelineStageCompletionToken Pending { get; private set; }

        public void Start(LogicalStageKey key, int callSiteId, Environment environment, PipelineStageCompletionToken completion)
        {
            Trace.Add($"{environment.Name}:{callSiteId}");
            completion.TryComplete();
        }

        public void EnterBoundary(LogicalStageKey key, int callSiteId, Environment environment, PipelineStageCompletionToken completion)
        {
            Trace.Add($"enter:{environment.Name}:{callSiteId}");
            if (Hold)
            {
                Pending = completion;
                return;
            }

            using var child = new CompiledPipelinePlan<Environment>(new PipelineTemplate([new(new LogicalStageKey("child"))], []));
            ValueTask work = child.ExecuteAsync(this, new Environment("child"));
            Assert.True(work.IsCompletedSuccessfully);
            work.GetAwaiter().GetResult();
            completion.TryComplete();
        }
    }

    private sealed class TemplateOwner
    {
        internal PipelineTemplate Metadata { get; } = new(
            [new(new LogicalStageKey("before")), new(new LogicalStageKey("boundary")), new(new LogicalStageKey("after"))],
            [new(0, 1), new(1, 2)]);
    }
}

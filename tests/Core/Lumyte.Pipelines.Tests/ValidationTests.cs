using Xunit;

namespace Lumyte.Pipelines.Tests;

/// <summary>Boundaries of builder ownership, budget and single-use execution.</summary>
public sealed class ValidationTests
{
    /// <summary>Default and foreign handles never introduce dependencies.</summary>
    [Fact]
    public void HandlesAreBuilderOwned()
    {
        using var first = new PipelineBuilder();
        using var second = new PipelineBuilder();
        PipelineStageHandle a = first.Add(new LogicalStageKey("a"));
        PipelineStageHandle foreign = second.Add(new LogicalStageKey("foreign"));
        Assert.Throws<ArgumentException>(() => first.After(a, default));
        Assert.Throws<ArgumentException>(() => first.After(a, foreign));
        Assert.Throws<ArgumentNullException>(() => first.Add(default));
        Assert.Throws<ArgumentOutOfRangeException>(() => first.Add(new LogicalStageKey("bad"), (PipelineJoin)100));
        Assert.Throws<ArgumentOutOfRangeException>(() => first.After(a, a, (PipelineCondition)100));
    }

    /// <summary>Compile rejects cycles and closes the builder even after failed validation.</summary>
    [Fact]
    public void CyclesAndRepeatedDependenciesAreRejected()
    {
        using var builder = new PipelineBuilder();
        PipelineStageHandle a = builder.Add(new LogicalStageKey("a"));
        PipelineStageHandle b = builder.Add(new LogicalStageKey("b"));
        builder.After(b, a);
        Assert.Throws<ArgumentException>(() => builder.After(b, a));
        builder.After(a, b);
        Assert.Throws<InvalidOperationException>(() => builder.Compile());
        Assert.Throws<InvalidOperationException>(() => builder.Compile());
        using var self = new PipelineBuilder();
        PipelineStageHandle node = self.Add(new LogicalStageKey("self"));
        self.After(node, node);
        Assert.Throws<InvalidOperationException>(() => self.Compile());
    }

    /// <summary>Finite zero, negative, stage, edge and control limits are enforced.</summary>
    [Fact]
    public void BudgetsAreValidatedBeforeGraphGrowth()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PipelineBuilder(new PipelineBudget { MaxStages = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PipelineBuilder(new PipelineBudget { MaxEdges = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PipelineBuilder(new PipelineBudget { MaxControls = -1 }));
        using var empty = new PipelineBuilder(new PipelineBudget { MaxStages = 0, MaxEdges = 0, MaxControls = 0 });
        Assert.Throws<InvalidOperationException>(() => empty.Add(new LogicalStageKey("overflow")));
        using CompiledPipelinePlan emptyPlan = empty.Compile();
        using var bounded = new PipelineBuilder(new PipelineBudget { MaxStages = 3, MaxEdges = 1 });
        PipelineStageHandle a = bounded.Add(new LogicalStageKey("a"));
        PipelineStageHandle b = bounded.Add(new LogicalStageKey("b"));
        PipelineStageHandle c = bounded.Add(new LogicalStageKey("c"));
        Assert.Throws<InvalidOperationException>(() => bounded.Add(new LogicalStageKey("d")));
        bounded.After(b, a);
        Assert.Throws<InvalidOperationException>(() => bounded.After(c, b));
        using var controls = new PipelineBuilder(new PipelineBudget { MaxControls = 0 });
        PipelineStageHandle x = controls.Add(new LogicalStageKey("x"));
        PipelineStageHandle y = controls.Add(new LogicalStageKey("y"));
        PipelineStageHandle z = controls.Add(new LogicalStageKey("z"));
        controls.After(z, x);
        controls.After(z, y);
        Assert.Throws<InvalidOperationException>(() => controls.Compile());
    }

    /// <summary>Oversized includes are atomic and templates cannot yield executable plans.</summary>
    [Fact]
    public void TemplateIncludeReservesWholeInvocation()
    {
        using var templateBuilder = new PipelineTemplateBuilder();
        templateBuilder.Add(new LogicalStageKey("first"));
        templateBuilder.Add(new LogicalStageKey("second"));
        PipelineTemplate template = templateBuilder.Build();
        Assert.Equal(2, template.StageCount);
        Assert.Throws<InvalidOperationException>(() => templateBuilder.Build());
        Assert.Throws<InvalidOperationException>(() => templateBuilder.Add(new LogicalStageKey("late")));
        using var builder = new PipelineBuilder(new PipelineBudget { MaxStages = 1 });
        Assert.Throws<InvalidOperationException>(() => builder.Include(template));
        builder.Add(new LogicalStageKey("stillFits"));
        using CompiledPipelinePlan plan = builder.Compile();
        Assert.Equal(1, plan.StageCount);
    }

    /// <summary>Disposal and invalid executor arguments have deterministic behavior.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task DisposalAndArgumentsAreDeterministicAsync()
    {
        var builder = new PipelineBuilder();
        builder.Dispose();
        builder.Dispose();
        Assert.Throws<InvalidOperationException>(() => builder.Compile());
        using var empty = new PipelineBuilder();
        using CompiledPipelinePlan plan = empty.Compile();
        Assert.Throws<ArgumentNullException>(() => plan.ExecuteAsync<int>(null!, 0));
        await plan.ExecuteAsync(new Executor((_, token) => Assert.True(token.TryComplete())), 0);
        using var other = new PipelineBuilder();
        CompiledPipelinePlan disposed = other.Compile();
        disposed.Dispose();
        disposed.Dispose();
        Assert.Throws<ObjectDisposedException>(() => disposed.ExecuteAsync(new Executor((_, _) => { }), 0));
    }

    /// <summary>The first original exception wins after every started branch terminates.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task FirstFaultSurvivesCancellationAndLaterFaultAsync()
    {
        using var builder = new PipelineBuilder();
        builder.Add(new LogicalStageKey("first"));
        builder.Add(new LogicalStageKey("second"));
        using CompiledPipelinePlan plan = builder.Compile();
        using var cancellation = new CancellationTokenSource();
        var tokens = new List<PipelineStageCompletionToken>();
        Task task = plan.ExecuteAsync(new Executor((_, token) => tokens.Add(token)), 0, cancellation.Token).AsTask();
        var first = new OperationCanceledException("unrequested cancellation is a fault");
        Assert.True(tokens[0].TryFail(first));
        cancellation.Cancel();
        Assert.False(task.IsCompleted);
        Assert.True(tokens[1].TryFail(new InvalidOperationException("later")));
        Assert.Same(first, await Assert.ThrowsAsync<OperationCanceledException>(() => task));
        Assert.True(task.IsFaulted);
    }

    /// <summary>Explicit stage cancellation drains its sibling without inventing an exception fault.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task StageCancellationDrainsAsync()
    {
        using var builder = new PipelineBuilder();
        builder.Add(new LogicalStageKey("one"));
        builder.Add(new LogicalStageKey("two"));
        using CompiledPipelinePlan plan = builder.Compile();
        var tokens = new List<PipelineStageCompletionToken>();
        Task task = plan.ExecuteAsync(new Executor((_, token) => tokens.Add(token)), 0).AsTask();
        Assert.True(tokens[0].TryCancel());
        Assert.False(task.IsCompleted);
        Assert.True(tokens[1].TryComplete());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.True(task.IsCanceled);
    }

    /// <summary>Tokens from two plans always notify their original owner, never an ambient execution.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task CompletionCannotCrossPlanOwnershipAsync()
    {
        using var firstBuilder = new PipelineBuilder();
        firstBuilder.Add(new LogicalStageKey("first"));
        using var secondBuilder = new PipelineBuilder();
        secondBuilder.Add(new LogicalStageKey("second"));
        using CompiledPipelinePlan first = firstBuilder.Compile();
        using CompiledPipelinePlan second = secondBuilder.Compile();
        PipelineStageCompletionToken firstToken = default;
        PipelineStageCompletionToken secondToken = default;
        Task firstTask = first.ExecuteAsync(new Executor((_, token) => firstToken = token), 0).AsTask();
        Task secondTask = second.ExecuteAsync(new Executor((_, token) => secondToken = token), 0).AsTask();
        Assert.True(firstToken.TryComplete());
        await firstTask;
        Assert.False(secondTask.IsCompleted);
        Assert.False(firstToken.TryComplete());
        Assert.True(secondToken.TryComplete());
        await secondTask;
    }

    /// <summary>Two simultaneous callers have exactly one execution winner.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task SimultaneousClaimsHaveOneWinnerAsync()
    {
        using var builder = new PipelineBuilder();
        builder.Add(new LogicalStageKey("one"));
        using CompiledPipelinePlan plan = builder.Compile();
        var begin = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int starts = 0;
        int rejected = 0;
        var executor = new Executor((_, token) =>
        {
            Interlocked.Increment(ref starts);
            Assert.True(token.TryComplete());
        });
        Task[] callers = Enumerable.Range(0, 16).Select(async _ =>
        {
            await begin.Task;
            try
            {
                await plan.ExecuteAsync(executor, 0);
            }
            catch (InvalidOperationException)
            {
                Interlocked.Increment(ref rejected);
            }
        }).ToArray();
        begin.SetResult();
        await Task.WhenAll(callers);
        Assert.Equal(1, starts);
        Assert.Equal(15, rejected);
    }

    /// <summary>Different conditions on the same endpoints are distinct inputs combined by the successor join.</summary>
    /// <param name="join">The successor's condition-combination rule.</param>
    /// <param name="shouldStart">Whether either successful port is sufficient.</param>
    /// <returns>The asynchronous verification.</returns>
    [Theory]
    [InlineData(PipelineJoin.All, false)]
    [InlineData(PipelineJoin.Any, true)]
    public async Task DifferentConditionsOnSameEndpointsAreCombinedAsync(PipelineJoin join, bool shouldStart)
    {
        using var builder = new PipelineBuilder();
        PipelineStageHandle source = builder.Add(new LogicalStageKey("source"));
        PipelineStageHandle after = builder.Add(new LogicalStageKey("after"), join);
        builder.After(after, source, PipelineCondition.True);
        builder.After(after, source, PipelineCondition.False);
        Assert.Throws<ArgumentException>(() => builder.After(after, source, PipelineCondition.True));
        using CompiledPipelinePlan plan = builder.Compile();
        bool started = false;
        var executor = new Executor((key, token) =>
        {
            started |= key.Id == "after";
            Assert.True(token.TryComplete());
        });
        await plan.ExecuteAsync(executor, 0);
        Assert.Equal(shouldStart, started);
    }

    private sealed class Executor(Action<LogicalStageKey, PipelineStageCompletionToken> action) : IPipelineStageExecutor<int>
    {
        public void Start(LogicalStageKey key, int callSiteId, int context, PipelineStageCompletionToken completion) => action(key, completion);
    }
}

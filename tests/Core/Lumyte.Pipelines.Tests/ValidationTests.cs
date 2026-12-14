using Xunit;

namespace Lumyte.Pipelines.Tests;

/// <summary>Direct constructor validation, immutable snapshots and single-use execution.</summary>
public sealed class ValidationTests
{
    /// <summary>Default keys, enum values and invalid endpoint indices are rejected before execution.</summary>
    [Fact]
    public void InvalidDescriptorsAreRejected()
    {
        PipelineStageDefinition[] stages = [new(new LogicalStageKey("a")), new(new LogicalStageKey("b"))];
        Assert.Throws<ArgumentNullException>(() => new CompiledPipelinePlan([default], []));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CompiledPipelinePlan([new(new LogicalStageKey("bad"), (PipelineJoin)100)], []));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CompiledPipelinePlan(stages, [new(0, 1, (PipelineCondition)100)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CompiledPipelinePlan(stages, [new(-1, 1)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CompiledPipelinePlan(stages, [new(0, -1)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CompiledPipelinePlan(stages, [new(0, 2)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CompiledPipelinePlan(stages, [new(int.MaxValue, 1)]));
        Assert.Throws<ArgumentException>(() => new CompiledPipelinePlan(stages, [default]));
    }

    /// <summary>Self edges, exact duplicate triples and cycles are rejected by construction.</summary>
    [Fact]
    public void CyclesAndRepeatedDependenciesAreRejected()
    {
        PipelineStageDefinition[] stages = [new(new LogicalStageKey("a")), new(new LogicalStageKey("b"))];
        Assert.Throws<ArgumentException>(() => new CompiledPipelinePlan(stages, [new(0, 0)]));
        Assert.Throws<ArgumentException>(() => new CompiledPipelinePlan(stages, [new(0, 1), new(0, 1)]));
        Assert.Throws<InvalidOperationException>(() => new CompiledPipelinePlan(stages, [new(0, 1), new(1, 0)]));
    }

    /// <summary>Negative, zero, finite and maximum integer capacities are checked without allocating to capacity.</summary>
    [Fact]
    public void BudgetsAreValidatedBeforeGraphCopies()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CompiledPipelinePlan([], [], new PipelineBudget { MaxStages = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CompiledPipelinePlan([], [], new PipelineBudget { MaxEdges = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CompiledPipelinePlan([], [], new PipelineBudget { MaxControls = -1 }));
        PipelineStageDefinition[] stages = [new(new LogicalStageKey("a")), new(new LogicalStageKey("b")), new(new LogicalStageKey("c"))];
        Assert.Throws<InvalidOperationException>(() => new CompiledPipelinePlan(stages, [], new PipelineBudget { MaxStages = 2 }));
        Assert.Throws<InvalidOperationException>(() => new CompiledPipelinePlan(stages, [new(0, 1)], new PipelineBudget { MaxEdges = 0 }));
        Assert.Throws<InvalidOperationException>(() => new CompiledPipelinePlan(stages, [new(0, 2), new(1, 2)], new PipelineBudget { MaxControls = 0 }));
        using var empty = new CompiledPipelinePlan([], [], new PipelineBudget { MaxStages = 0, MaxEdges = 0, MaxControls = 0 });
        using var maximum = new CompiledPipelinePlan(stages, [new(0, 1)], new PipelineBudget { MaxStages = int.MaxValue, MaxEdges = int.MaxValue, MaxControls = int.MaxValue });
        Assert.Equal(3, maximum.StageCount);
    }

    /// <summary>Immutable concatenation reserves total capacity and plan construction rechecks template capacities.</summary>
    [Fact]
    public void TemplateCompositionChecksWholeGraph()
    {
        var template = new PipelineTemplate([new(new LogicalStageKey("one"))], []);
        Assert.Throws<InvalidOperationException>(() => template.Concat(template, budget: new PipelineBudget { MaxStages = 1 }));
        Assert.Throws<ArgumentNullException>(() => template.Concat(null!));
        Assert.Throws<InvalidOperationException>(() => new CompiledPipelinePlan(template, new PipelineBudget { MaxStages = 0 }));
        Assert.Throws<ArgumentNullException>(() => new CompiledPipelinePlan((PipelineTemplate)null!));
        Assert.Equal(1, template.StageCount);
        var chain = new PipelineTemplate(
            [new(new LogicalStageKey("a")), new(new LogicalStageKey("b"))],
            [new(before: 0, after: 1)]);
        Assert.Throws<InvalidOperationException>(() => chain.Concat(chain, [new(before: 2, after: 1)], new PipelineBudget { MaxControls = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => chain.Concat(chain, [new(before: int.MaxValue, after: 1)]));
        Assert.Throws<InvalidOperationException>(() => chain.Concat(chain, [new(before: 3, after: 0), new(before: 1, after: 2)]));
    }

    /// <summary>Disposal and invalid executor arguments have deterministic behavior.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task DisposalAndArgumentsAreDeterministicAsync()
    {
        using var plan = new CompiledPipelinePlan([], []);
        Assert.Throws<ArgumentNullException>(() => plan.ExecuteAsync<int>(null!, 0));
        await plan.ExecuteAsync(new Executor((_, token) => Assert.True(token.TryComplete())), 0);
        var disposed = new CompiledPipelinePlan([], []);
        disposed.Dispose();
        disposed.Dispose();
        Assert.Throws<ObjectDisposedException>(() => disposed.ExecuteAsync(new Executor((_, _) => { }), 0));
    }

    /// <summary>Both direct plans and templates snapshot caller stage and dependency arrays.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task CallerArrayMutationCannotChangePlansOrTemplatesAsync()
    {
        PipelineStageDefinition[] stages = [new(new LogicalStageKey("a")), new(new LogicalStageKey("b"))];
        PipelineDependency[] dependencies = [new(before: 0, after: 1)];
        using var plan = new CompiledPipelinePlan(stages, dependencies);
        var template = new PipelineTemplate(stages, dependencies);
        stages[0] = default;
        stages[1] = new PipelineStageDefinition(new LogicalStageKey("changed"));
        dependencies[0] = default;
        var calls = new List<string>();
        var executor = new Executor((key, token) =>
        {
            calls.Add(key.Id);
            Assert.True(token.TryComplete());
        });
        await plan.ExecuteAsync(executor, 0);
        Assert.Equal(new[] { "a", "b" }, calls);
        calls.Clear();
        PipelineTemplate composition = template.Concat(template, [new(before: 1, after: 2)]);
        using var other = new CompiledPipelinePlan(composition);
        await other.ExecuteAsync(executor, 0);
        Assert.Equal(new[] { "a", "b", "a", "b" }, calls);
        Assert.Equal("a", template.Stages[0].Key.Id);
        Assert.Equal(new PipelineDependency(0, 1), template.Dependencies[0]);
    }

    /// <summary>The public surface exposes direct descriptors and no legacy mutable construction or run wrapper.</summary>
    [Fact]
    public void PublicSurfaceHasOnlyDirectConstruction()
    {
        Type[] exported = typeof(CompiledPipelinePlan).Assembly.GetExportedTypes();
        Assert.DoesNotContain(exported, type => (type.Name.Contains("Builder", StringComparison.Ordinal) && type != typeof(PipelineStateLayoutBuilder)) || type.Name.Contains("Handle", StringComparison.Ordinal) || type.Name.Contains("Run", StringComparison.Ordinal));
        Assert.DoesNotContain(exported.SelectMany(type => type.GetMethods()), method => method.Name is "Compile" or "Prepare" or "PrepareAsync" or "Run" or "Reset");
        Assert.NotNull(typeof(CompiledPipelinePlan).GetConstructor([typeof(ReadOnlySpan<PipelineStageDefinition>), typeof(ReadOnlySpan<PipelineDependency>), typeof(PipelineBudget)]));
        Assert.Equal(typeof(ReadOnlySpan<PipelineStageDefinition>), typeof(PipelineTemplate).GetProperty("Stages")!.PropertyType);
        Assert.Equal(typeof(ReadOnlySpan<PipelineDependency>), typeof(PipelineTemplate).GetProperty("Dependencies")!.PropertyType);
    }

    /// <summary>The first original exception wins after every started branch terminates.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task FirstFaultSurvivesCancellationAndLaterFaultAsync()
    {
        var stages = new List<PipelineStageDefinition>();
        var dependencies = new List<PipelineDependency>();
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("first")));
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("second")));
        using var plan = new CompiledPipelinePlan(stages.ToArray(), dependencies.ToArray());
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
        var stages = new List<PipelineStageDefinition>();
        var dependencies = new List<PipelineDependency>();
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("one")));
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("two")));
        using var plan = new CompiledPipelinePlan(stages.ToArray(), dependencies.ToArray());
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
        using var first = new CompiledPipelinePlan([new(new LogicalStageKey("first"))], []);
        using var second = new CompiledPipelinePlan([new(new LogicalStageKey("second"))], []);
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
        var stages = new List<PipelineStageDefinition>();
        var dependencies = new List<PipelineDependency>();
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("one")));
        using var plan = new CompiledPipelinePlan(stages.ToArray(), dependencies.ToArray());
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
        var stages = new List<PipelineStageDefinition>();
        var dependencies = new List<PipelineDependency>();
        int source = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("source")));
        int after = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("after"), join));
        dependencies.Add(new PipelineDependency(source, after, PipelineCondition.True));
        dependencies.Add(new PipelineDependency(source, after, PipelineCondition.False));
        using var plan = new CompiledPipelinePlan(stages.ToArray(), dependencies.ToArray());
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

using System.Collections.Concurrent;
using Xunit;

namespace Lumyte.Pipelines.Tests;

/// <summary>Executable examples of logical composition and external completion.</summary>
public sealed class PipelineTests
{
    /// <summary>A long synchronous chain never recursively calls the dispatcher.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task SynchronousChainIsIterativeAsync()
    {
        var stages = new List<PipelineStageDefinition>();
        var dependencies = new List<PipelineDependency>();
        int previous = -1;
        for (int i = 0; i < 4096; i++)
        {
            int current = stages.Count;
            stages.Add(new PipelineStageDefinition(new LogicalStageKey("increment")));
            if (i != 0)
            {
                dependencies.Add(new PipelineDependency(previous, current));
            }

            previous = current;
        }

        using var plan = new CompiledPipelinePlan(stages.ToArray(), dependencies.ToArray());
        int depth = 0;
        int maximumDepth = 0;
        int count = 0;
        var executor = new DelegateExecutor<int>((_, _, _, token) =>
        {
            maximumDepth = Math.Max(maximumDepth, ++depth);
            count++;
            Assert.True(token.TryComplete());
            depth--;
        });
        await plan.ExecuteAsync(executor, 0);
        Assert.Equal(4096, count);
        Assert.Equal(1, maximumDepth);
    }

    /// <summary>Both independent branches start before either notification; shared producers run once.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task ForkJoinStartsEveryReadyBranchAsync()
    {
        var stages = new List<PipelineStageDefinition>();
        var dependencies = new List<PipelineDependency>();
        int producer = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("producer")));
        int a = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("a")));
        int b = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("b")));
        int join = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("join")));
        dependencies.Add(new PipelineDependency(producer, a));
        dependencies.Add(new PipelineDependency(producer, b));
        dependencies.Add(new PipelineDependency(a, join));
        dependencies.Add(new PipelineDependency(b, join));
        using var plan = new CompiledPipelinePlan(stages.ToArray(), dependencies.ToArray());
        var pending = new Dictionary<string, PipelineStageCompletionToken>();
        var started = new List<string>();
        var executor = new DelegateExecutor<int>((key, _, _, token) =>
        {
            started.Add(key.Id);
            if (key.Id is "a" or "b")
            {
                pending.Add(key.Id, token);
            }
            else
            {
                Assert.True(token.TryComplete());
            }
        });
        Task task = plan.ExecuteAsync(executor, 0).AsTask();
        Assert.Equal(new[] { "producer", "a", "b" }, started);
        Assert.False(task.IsCompleted);
        Assert.True(pending["a"].TryComplete());
        Assert.DoesNotContain("join", started);
        Assert.True(pending["b"].TryComplete());
        await task;
        Assert.Equal(new[] { "producer", "a", "b", "join" }, started);
    }

    /// <summary>Both branch ports propagate skip; AND skips and OR merges without hanging.</summary>
    /// <param name="selected">The selected branch.</param>
    /// <returns>The asynchronous verification.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BranchPortsAndExplicitJoinsAsync(bool selected)
    {
        var stages = new List<PipelineStageDefinition>();
        var dependencies = new List<PipelineDependency>();
        int branch = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("branch")));
        int yes = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("yes")));
        int no = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("no")));
        int all = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("all")));
        int any = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("any"), PipelineJoin.Any));
        int final = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("final")));
        dependencies.Add(new PipelineDependency(branch, yes, PipelineCondition.True));
        dependencies.Add(new PipelineDependency(branch, no, PipelineCondition.False));
        dependencies.Add(new PipelineDependency(yes, all));
        dependencies.Add(new PipelineDependency(no, all));
        dependencies.Add(new PipelineDependency(yes, any));
        dependencies.Add(new PipelineDependency(no, any));
        dependencies.Add(new PipelineDependency(all, final, PipelineCondition.Always));
        dependencies.Add(new PipelineDependency(any, final));
        var started = new List<string>();
        using var plan = new CompiledPipelinePlan(stages.ToArray(), dependencies.ToArray());
        var executor = new DelegateExecutor<int>((key, _, _, token) =>
        {
            started.Add(key.Id);
            Assert.True(token.TryComplete(selected));
        });
        await plan.ExecuteAsync(executor, 0);
        Assert.Equal(new[] { "branch", selected ? "yes" : "no", "any", "final" }, started);
    }

    /// <summary>Prepare and payload run in parallel; publishing waits for the external completion notification.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task SubmitIsNotExternalCompletionAsync()
    {
        var stages = new List<PipelineStageDefinition>();
        var dependencies = new List<PipelineDependency>();
        int prepare = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("PrepareResources")));
        int payload = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("Payload")));
        int record = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("Record")));
        int submit = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("Submit")));
        int wait = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("Wait"), cleanup: true));
        int publish = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("Publish")));
        dependencies.Add(new PipelineDependency(prepare, record));
        dependencies.Add(new PipelineDependency(payload, record));
        dependencies.Add(new PipelineDependency(record, submit));
        dependencies.Add(new PipelineDependency(submit, wait, PipelineCondition.Always));
        dependencies.Add(new PipelineDependency(wait, publish));
        var pending = new Dictionary<string, PipelineStageCompletionToken>();
        var state = new List<string>();
        bool accepted = false;
        var executor = new DelegateExecutor<List<string>>((key, _, context, token) =>
        {
            context.Add(key.Id);
            if (key.Id == "Submit")
            {
                accepted = true;
            }

            if (key.Id is "PrepareResources" or "Payload" || (key.Id == "Wait" && accepted))
            {
                pending.Add(key.Id, token);
            }
            else
            {
                Assert.True(token.TryComplete());
            }
        });
        using var plan = new CompiledPipelinePlan(stages.ToArray(), dependencies.ToArray());
        Task task = plan.ExecuteAsync(executor, state).AsTask();
        Assert.Equal(new[] { "PrepareResources", "Payload" }, state);
        Assert.True(pending["PrepareResources"].TryComplete());
        Assert.True(pending["Payload"].TryComplete());
        Assert.Contains("Submit", state);
        Assert.Contains("Wait", state);
        Assert.DoesNotContain("Publish", state);
        var actualEnd = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task notification = NotifyAsync(actualEnd.Task, pending["Wait"]);
        Assert.False(task.IsCompleted);
        actualEnd.SetResult();
        await notification;
        await task;
        Assert.Equal("Publish", state[^1]);
    }

    /// <summary>Two invocations flatten into distinct call sites and two plans use independent typed inputs.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task TemplatesFlattenAndPlansAreIndependentAsync()
    {
        var template = new PipelineTemplate(
            [new(new LogicalStageKey("input")), new(new LogicalStageKey("increment"))],
            [new(before: 0, after: 1)]);
        PipelineTemplate composition = template.Concat(template, [new(before: 1, after: 2)]);
        foreach (int initial in new[] { 10, 20 })
        {
            using var plan = new CompiledPipelinePlan(composition);
            var calls = new List<int>();
            var values = new Dictionary<int, int>();
            var executor = new DelegateExecutor<int>((key, site, context, token) =>
            {
                calls.Add(site);
                values[site] = key.Id == "increment" ? context + 1 : context;
                Assert.True(token.TryComplete());
            });
            await plan.ExecuteAsync(executor, initial);
            Assert.Equal(new[] { 0, 1, 2, 3 }, calls);
            Assert.Equal(initial + 1, values[1]);
            Assert.Equal(initial + 1, values[3]);
        }
    }

    /// <summary>Empty plans still consume their unique execution claim.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task EmptyGraphIsOneShotAsync()
    {
        var stages = new List<PipelineStageDefinition>();
        var dependencies = new List<PipelineDependency>();
        using var plan = new CompiledPipelinePlan(stages.ToArray(), dependencies.ToArray());
        var executor = new DelegateExecutor<int>((_, _, _, _) => throw new InvalidOperationException());
        await plan.ExecuteAsync(executor, 0);
        Assert.Throws<InvalidOperationException>(() => plan.ExecuteAsync(executor, 0));
        Assert.Equal(0, plan.StageCount);
    }

    /// <summary>Cancellation claims the plan, skips normal work and still runs explicit cleanup.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task PreCanceledExecutionIsConsumedAsync()
    {
        var stages = new List<PipelineStageDefinition>();
        var dependencies = new List<PipelineDependency>();
        int normal = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("normal")));
        int cleanup = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("cleanup"), cleanup: true));
        dependencies.Add(new PipelineDependency(normal, cleanup, PipelineCondition.Always));
        using var plan = new CompiledPipelinePlan(stages.ToArray(), dependencies.ToArray());
        var calls = new List<string>();
        var executor = new DelegateExecutor<int>((key, _, _, token) =>
        {
            calls.Add(key.Id);
            Assert.True(token.TryComplete());
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => plan.ExecuteAsync(executor, 0, new CancellationToken(true)).AsTask());
        Assert.Equal(new[] { "cleanup" }, calls);
        Assert.Throws<InvalidOperationException>(() => plan.ExecuteAsync(executor, 0));
    }

    /// <summary>A pending sibling must end before faults or cleanup can finish the plan.</summary>
    /// <param name="cancel">Whether cancellation or failure stops normal work.</param>
    /// <returns>The asynchronous verification.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailureAndCancellationDrainStartedWorkAsync(bool cancel)
    {
        var stages = new List<PipelineStageDefinition>();
        var dependencies = new List<PipelineDependency>();
        int a = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("a")));
        int b = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("b")));
        int downstream = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("downstream")));
        int cleanup = stages.Count;
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("cleanup"), cleanup: true));
        dependencies.Add(new PipelineDependency(a, downstream));
        dependencies.Add(new PipelineDependency(a, cleanup, PipelineCondition.Always));
        using var plan = new CompiledPipelinePlan(stages.ToArray(), dependencies.ToArray());
        using var cancellation = new CancellationTokenSource();
        var tokens = new Dictionary<string, PipelineStageCompletionToken>();
        var calls = new List<string>();
        var executor = new DelegateExecutor<int>((key, _, _, token) =>
        {
            calls.Add(key.Id);
            if (key.Id == "cleanup")
            {
                Assert.True(token.TryComplete());
            }
            else
            {
                tokens[key.Id] = token;
            }
        });
        Task task = plan.ExecuteAsync(executor, 0, cancellation.Token).AsTask();
        var original = new InvalidOperationException("first");
        if (cancel)
        {
            cancellation.Cancel();
            Assert.True(tokens["a"].TryComplete());
        }
        else
        {
            Assert.True(tokens["a"].TryFail(original));
        }

        Assert.False(task.IsCompleted);
        Assert.DoesNotContain("cleanup", calls);
        Assert.Throws<InvalidOperationException>(() => plan.Dispose());
        Assert.True(tokens["b"].TryComplete());
        if (cancel)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        }
        else
        {
            Assert.Same(original, await Assert.ThrowsAsync<InvalidOperationException>(() => task));
        }

        Assert.Equal(new[] { "a", "b", "cleanup" }, calls);
    }

    /// <summary>Dispatcher exceptions before and after inline completion remain observable.</summary>
    /// <param name="endFirst">Whether completion precedes the throw.</param>
    /// <returns>The asynchronous verification.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StartThrowIsNeverLostAsync(bool endFirst)
    {
        var stages = new List<PipelineStageDefinition>();
        var dependencies = new List<PipelineDependency>();
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("throw")));
        using var plan = new CompiledPipelinePlan(stages.ToArray(), dependencies.ToArray());
        var original = new InvalidOperationException("dispatcher");
        var executor = new DelegateExecutor<int>((_, _, _, token) =>
        {
            if (endFirst)
            {
                Assert.True(token.TryComplete());
            }

            throw original;
        });
        Assert.Same(original, await Assert.ThrowsAsync<InvalidOperationException>(() => plan.ExecuteAsync(executor, 0).AsTask()));
    }

    /// <summary>Invalid and repeated completion capabilities cannot decrement counts twice.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task CompletionCapabilitiesAreCheckedAsync()
    {
        PipelineStageCompletionToken invalid = default;
        Assert.False(invalid.TryComplete());
        Assert.False(invalid.TryCancel());
        Assert.False(invalid.TryFail(new InvalidOperationException()));
        Assert.Throws<ArgumentNullException>(() => invalid.TryFail(null!));
        var stages = new List<PipelineStageDefinition>();
        var dependencies = new List<PipelineDependency>();
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("pending")));
        using var plan = new CompiledPipelinePlan(stages.ToArray(), dependencies.ToArray());
        PipelineStageCompletionToken saved = default;
        Task task = plan.ExecuteAsync(new DelegateExecutor<int>((_, _, _, token) => saved = token), 0).AsTask();
        Assert.True(saved.TryComplete());
        Assert.False(saved.TryComplete());
        Assert.False(saved.TryFail(new InvalidOperationException()));
        await task;
        plan.Dispose();
        Assert.False(saved.TryCancel());
    }

    /// <summary>Concurrent execution has one winner and parallel callback notifications lose no wakeups.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task ConcurrentClaimAndParallelCompletionAsync()
    {
        for (int iteration = 0; iteration < 24; iteration++)
        {
            var stages = new List<PipelineStageDefinition>();
            var dependencies = new List<PipelineDependency>();
            for (int i = 0; i < 64; i++)
            {
                stages.Add(new PipelineStageDefinition(new LogicalStageKey("parallel")));
            }

            using var plan = new CompiledPipelinePlan(stages.ToArray(), dependencies.ToArray());
            var tokens = new ConcurrentBag<PipelineStageCompletionToken>();
            var executor = new DelegateExecutor<int>((_, _, _, token) => tokens.Add(token));
            Task execution = plan.ExecuteAsync(executor, 0).AsTask();
            await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => Assert.Throws<InvalidOperationException>(() => plan.ExecuteAsync(executor, 0)))));
            Assert.Equal(64, tokens.Count);
            await Task.WhenAll(tokens.Select(token => Task.Run(() => Assert.True(token.TryComplete()))));
            await execution.WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    private static async Task NotifyAsync(Task actualEnd, PipelineStageCompletionToken token)
    {
        await actualEnd;
        Assert.True(token.TryComplete());
    }

    private sealed class DelegateExecutor<TContext>(Action<LogicalStageKey, int, TContext, PipelineStageCompletionToken> action) : IPipelineStageExecutor<TContext>
    {
        public void Start(LogicalStageKey key, int callSiteId, TContext context, PipelineStageCompletionToken completion) => action(key, callSiteId, context, completion);
    }
}

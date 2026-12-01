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
        using var builder = new PipelineBuilder();
        PipelineStageHandle previous = default;
        for (int i = 0; i < 4096; i++)
        {
            PipelineStageHandle current = builder.Add(new LogicalStageKey("increment"));
            if (i != 0)
            {
                builder.After(current, previous);
            }

            previous = current;
        }

        using CompiledPipelinePlan plan = builder.Compile();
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
        using var builder = new PipelineBuilder();
        PipelineStageHandle producer = builder.Add(new LogicalStageKey("producer"));
        PipelineStageHandle a = builder.Add(new LogicalStageKey("a"));
        PipelineStageHandle b = builder.Add(new LogicalStageKey("b"));
        PipelineStageHandle join = builder.Add(new LogicalStageKey("join"));
        builder.After(a, producer);
        builder.After(b, producer);
        builder.After(join, a);
        builder.After(join, b);
        using CompiledPipelinePlan plan = builder.Compile();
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
        using var builder = new PipelineBuilder();
        PipelineStageHandle branch = builder.Add(new LogicalStageKey("branch"));
        PipelineStageHandle yes = builder.Add(new LogicalStageKey("yes"));
        PipelineStageHandle no = builder.Add(new LogicalStageKey("no"));
        PipelineStageHandle all = builder.Add(new LogicalStageKey("all"));
        PipelineStageHandle any = builder.Add(new LogicalStageKey("any"), PipelineJoin.Any);
        PipelineStageHandle final = builder.Add(new LogicalStageKey("final"));
        builder.After(yes, branch, PipelineCondition.True);
        builder.After(no, branch, PipelineCondition.False);
        builder.After(all, yes);
        builder.After(all, no);
        builder.After(any, yes);
        builder.After(any, no);
        builder.After(final, all, PipelineCondition.Always);
        builder.After(final, any);
        var started = new List<string>();
        using CompiledPipelinePlan plan = builder.Compile();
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
        using var builder = new PipelineBuilder();
        PipelineStageHandle prepare = builder.Add(new LogicalStageKey("PrepareResources"));
        PipelineStageHandle payload = builder.Add(new LogicalStageKey("Payload"));
        PipelineStageHandle record = builder.Add(new LogicalStageKey("Record"));
        PipelineStageHandle submit = builder.Add(new LogicalStageKey("Submit"));
        PipelineStageHandle wait = builder.Add(new LogicalStageKey("Wait"), cleanup: true);
        PipelineStageHandle publish = builder.Add(new LogicalStageKey("Publish"));
        builder.After(record, prepare);
        builder.After(record, payload);
        builder.After(submit, record);
        builder.After(wait, submit, PipelineCondition.Always);
        builder.After(publish, wait);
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
        using CompiledPipelinePlan plan = builder.Compile();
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
        using var templateBuilder = new PipelineTemplateBuilder();
        PipelineStageHandle input = templateBuilder.Add(new LogicalStageKey("input"));
        PipelineStageHandle increment = templateBuilder.Add(new LogicalStageKey("increment"));
        templateBuilder.After(increment, input);
        PipelineTemplate template = templateBuilder.Build();
        foreach (int initial in new[] { 10, 20 })
        {
            using var builder = new PipelineBuilder();
            PipelineStageHandle[] first = builder.Include(template);
            PipelineStageHandle[] second = builder.Include(template);
            Assert.Throws<ArgumentException>(() => builder.After(first[1], input));
            builder.After(second[0], first[1]);
            using CompiledPipelinePlan plan = builder.Compile();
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
        using var builder = new PipelineBuilder();
        using CompiledPipelinePlan plan = builder.Compile();
        var executor = new DelegateExecutor<int>((_, _, _, _) => throw new InvalidOperationException());
        await plan.ExecuteAsync(executor, 0);
        Assert.Throws<InvalidOperationException>(() => plan.ExecuteAsync(executor, 0));
        Assert.Throws<InvalidOperationException>(() => builder.Compile());
        Assert.Throws<InvalidOperationException>(() => builder.Add(new LogicalStageKey("late")));
    }

    /// <summary>Cancellation claims the plan, skips normal work and still runs explicit cleanup.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task PreCanceledExecutionIsConsumedAsync()
    {
        using var builder = new PipelineBuilder();
        PipelineStageHandle normal = builder.Add(new LogicalStageKey("normal"));
        PipelineStageHandle cleanup = builder.Add(new LogicalStageKey("cleanup"), cleanup: true);
        builder.After(cleanup, normal, PipelineCondition.Always);
        using CompiledPipelinePlan plan = builder.Compile();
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
        using var builder = new PipelineBuilder();
        PipelineStageHandle a = builder.Add(new LogicalStageKey("a"));
        PipelineStageHandle b = builder.Add(new LogicalStageKey("b"));
        PipelineStageHandle downstream = builder.Add(new LogicalStageKey("downstream"));
        PipelineStageHandle cleanup = builder.Add(new LogicalStageKey("cleanup"), cleanup: true);
        builder.After(downstream, a);
        builder.After(cleanup, a, PipelineCondition.Always);
        using CompiledPipelinePlan plan = builder.Compile();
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
        using var builder = new PipelineBuilder();
        builder.Add(new LogicalStageKey("throw"));
        using CompiledPipelinePlan plan = builder.Compile();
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
        using var builder = new PipelineBuilder();
        builder.Add(new LogicalStageKey("pending"));
        using CompiledPipelinePlan plan = builder.Compile();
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
            using var builder = new PipelineBuilder();
            for (int i = 0; i < 64; i++)
            {
                builder.Add(new LogicalStageKey("parallel"));
            }

            using CompiledPipelinePlan plan = builder.Compile();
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

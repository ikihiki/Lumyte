using Xunit;

namespace Lumyte.Pipelines.Tests;

/// <summary>Exit hooks intercept actual terminal notifications before parent release.</summary>
public sealed class BoundaryExitTests
{
    /// <summary>Exit observes the same incoming environment before the successor starts.</summary>
    /// <returns>The verification task.</returns>
    [Fact]
    public async Task ExitPrecedesSuccessorAsync()
    {
        using CompiledPipelinePlan<Environment> plan = Create();
        var executor = new Executor();
        var environment = new Environment();
        ValueTask work = plan.ExecuteAsync(executor, environment);
        Assert.False(work.IsCompleted);
        Assert.True(executor.Pending.TryComplete());
        await work;
        Assert.Same(environment, executor.ExitedEnvironment);
        Assert.Equal(["enter", "exit", "after"], executor.Trace);
        Assert.Null(executor.Outcome.Error);
        Assert.False(executor.Outcome.IsCanceled);
        Assert.True(executor.Outcome.SelectedPort);
    }

    /// <summary>Failure or cancellation still exits and preserves the exact observed outcome.</summary>
    /// <param name="cancel">Whether to cancel rather than fault.</param>
    /// <returns>The verification task.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailureAndCancellationExitAsync(bool cancel)
    {
        using CompiledPipelinePlan<Environment> plan = Create();
        var executor = new Executor();
        ValueTask work = plan.ExecuteAsync(executor, new Environment());
        var error = new OperationCanceledException("fault, not cancellation");
        Assert.True(cancel ? executor.Pending.TryCancel() : executor.Pending.TryFail(error));
        Exception actual = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work.AsTask());
        Assert.Equal(cancel, work.IsCanceled);
        Assert.Equal(cancel, executor.Outcome.IsCanceled);
        if (!cancel)
        {
            Assert.Same(error, actual);
            Assert.Same(error, executor.Outcome.Error);
        }

        Assert.Equal(["enter", "exit"], executor.Trace);
    }

    /// <summary>Port availability is preserved rather than being changed by the hook.</summary>
    /// <returns>The verification task.</returns>
    [Fact]
    public async Task FalsePortDoesNotReleaseTrueConsumerAsync()
    {
        using CompiledPipelinePlan<Environment> plan = Create();
        var executor = new Executor();
        ValueTask work = plan.ExecuteAsync(executor, new Environment());
        Assert.True(executor.Pending.TryComplete(false));
        await work;
        Assert.False(executor.Outcome.SelectedPort);
        Assert.Equal(["enter", "exit"], executor.Trace);
    }

    /// <summary>An exit-hook fault completes the plan as faulted, without losing an earlier body fault.</summary>
    /// <param name="bodyFault">Whether a body fault already exists.</param>
    /// <returns>The verification task.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HookFailureCannotHangOrReplaceBodyFaultAsync(bool bodyFault)
    {
        using CompiledPipelinePlan<Environment> plan = Create();
        var hookError = new OperationCanceledException("exit fault");
        var bodyError = new InvalidOperationException("body fault");
        var executor = new Executor { ExitError = hookError };
        ValueTask work = plan.ExecuteAsync(executor, new Environment());
        Assert.True(bodyFault ? executor.Pending.TryFail(bodyError) : executor.Pending.TryComplete());
        Exception actual = await Assert.ThrowsAnyAsync<Exception>(() => work.AsTask());
        Assert.Same(bodyFault ? bodyError : hookError, actual);
        Assert.False(work.IsCanceled);
        Assert.Equal(["enter", "exit"], executor.Trace);
    }

    /// <summary>Entry throws are also paired with exit, without requiring an explicit body notification.</summary>
    /// <returns>The verification task.</returns>
    [Fact]
    public async Task EntryFailureExitsAsync()
    {
        using CompiledPipelinePlan<Environment> plan = Create();
        var error = new InvalidOperationException("entry failed");
        var executor = new Executor { EntryError = error };
        await Assert.ThrowsAsync<InvalidOperationException>(() => plan.ExecuteAsync(executor, new Environment()).AsTask());
        Assert.Same(error, executor.Outcome.Error);
        Assert.Equal(["enter", "exit"], executor.Trace);
    }

    /// <summary>A boundary suppressed before entry has no exit hook.</summary>
    /// <returns>The verification task.</returns>
    [Fact]
    public async Task UnenteredBoundaryDoesNotExitAsync()
    {
        using CompiledPipelinePlan<Environment> plan = Create();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var executor = new Executor();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => plan.ExecuteAsync(executor, new Environment(), cancellation.Token).AsTask());
        Assert.Empty(executor.Trace);
    }

    /// <summary>Concurrent and reentrant duplicate notifications execute exit once.</summary>
    /// <returns>The verification task.</returns>
    [Fact]
    public async Task ConcurrentNotificationsExitExactlyOnceAsync()
    {
        using CompiledPipelinePlan<Environment> plan = Create();
        var executor = new Executor { Reenter = true };
        ValueTask work = plan.ExecuteAsync(executor, new Environment());
        bool[] results = await Task.WhenAll(Enumerable.Range(0, 32).Select(_ => Task.Run(() => executor.Pending.TryComplete())));
        await work;
        Assert.Single(results, static accepted => accepted);
        Assert.False(executor.ReentryAccepted);
        Assert.Equal(["enter", "exit", "after"], executor.Trace);
    }

    /// <summary>The boundary stays active until the synchronous exit hook returns.</summary>
    /// <returns>The verification task.</returns>
    [Fact]
    public async Task ParentRemainsActiveDuringExitAsync()
    {
        using CompiledPipelinePlan<Environment> plan = Create();
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var executor = new Executor
        {
            ExitAction = () =>
            {
                entered.TrySetResult();
                if (!release.Wait(TimeSpan.FromSeconds(10)))
                {
                    throw new TimeoutException("Exit test was not released.");
                }
            },
        };
        ValueTask work = plan.ExecuteAsync(executor, new Environment());
        Task<bool> notification = Task.Run(() => executor.Pending.TryComplete());
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(work.IsCompleted);
            Assert.Throws<InvalidOperationException>(plan.Dispose);
            Assert.Equal(["enter", "exit"], executor.Trace);
        }
        finally
        {
            release.Set();
        }

        Assert.True(await notification);
        await work;
        Assert.Equal(["enter", "exit", "after"], executor.Trace);
    }

    private static CompiledPipelinePlan<Environment> Create() => new(
        new PipelineTemplate([new(new LogicalStageKey("boundary")), new(new LogicalStageKey("after"))], [new(0, 1, PipelineCondition.True)]), [0]);

    private sealed class Environment;

    private sealed class Executor : IPipelineEnvironmentExecutor<Environment>
    {
        internal List<string> Trace { get; } = [];

        internal PipelineStageCompletionToken Pending { get; private set; }

        internal Environment? ExitedEnvironment { get; private set; }

        internal PipelineBoundaryOutcome Outcome { get; private set; }

        internal Exception? EntryError { get; init; }

        internal Exception? ExitError { get; init; }

        internal bool Reenter { get; init; }

        internal Action? ExitAction { get; init; }

        internal bool ReentryAccepted { get; private set; }

        public void Start(LogicalStageKey key, int callSiteId, Environment environment, PipelineStageCompletionToken completion)
        {
            Trace.Add("after");
            completion.TryComplete();
        }

        public void EnterBoundary(LogicalStageKey key, int callSiteId, Environment environment, PipelineStageCompletionToken completion)
        {
            Trace.Add("enter");
            Pending = completion;
            if (EntryError is Exception error)
            {
                throw error;
            }
        }

        public void ExitBoundary(LogicalStageKey key, int callSiteId, Environment environment, PipelineBoundaryOutcome outcome)
        {
            Trace.Add("exit");
            ExitedEnvironment = environment;
            Outcome = outcome;
            ExitAction?.Invoke();
            if (Reenter)
            {
                ReentryAccepted = Pending.TryComplete();
            }

            if (ExitError is Exception error)
            {
                throw error;
            }
        }
    }
}

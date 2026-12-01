using Xunit;

namespace Lumyte.Pipelines.Tests;

/// <summary>Accepted external operations remain owned across cancellation and sibling failure.</summary>
public sealed class ExternalOwnershipTests
{
    /// <summary>A stop between Submit's inline completion and return cannot discard the external end wait.</summary>
    /// <param name="failSibling">Whether a previously started sibling fails instead of requesting cancellation.</param>
    /// <returns>The asynchronous verification.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AcceptedOperationWaitSurvivesStopBeforeSubmitReturnsAsync(bool failSibling)
    {
        using var builder = new PipelineBuilder();
        builder.Add(new LogicalStageKey("Sibling"));
        PipelineStageHandle submit = builder.Add(new LogicalStageKey("Submit"));
        PipelineStageHandle wait = builder.Add(new LogicalStageKey("Wait"), cleanup: true);
        PipelineStageHandle publish = builder.Add(new LogicalStageKey("Publish"));
        builder.After(wait, submit, PipelineCondition.Always);
        builder.After(publish, wait);
        using CompiledPipelinePlan plan = builder.Compile();
        using var cancellation = new CancellationTokenSource();
        var original = new InvalidOperationException("sibling failure after external acceptance");
        PipelineStageCompletionToken sibling = default;
        TaskCompletionSource? actualEnd = null;
        Task notification = Task.CompletedTask;
        bool accepted = false;
        bool waitStarted = false;
        bool published = false;
        var executor = new Executor((key, token) =>
        {
            switch (key.Id)
            {
                case "Sibling":
                    sibling = token;
                    break;
                case "Submit":
                    actualEnd = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    accepted = true;
                    Assert.True(token.TryComplete());
                    if (failSibling)
                    {
                        Assert.True(sibling.TryFail(original));
                    }
                    else
                    {
                        Assert.True(sibling.TryComplete());
                        cancellation.Cancel();
                    }

                    break;
                case "Wait":
                    waitStarted = true;
                    if (accepted)
                    {
                        notification = NotifyAsync(actualEnd!.Task, token);
                    }
                    else
                    {
                        Assert.True(token.TryComplete());
                    }

                    break;
                case "Publish":
                    published = true;
                    Assert.True(token.TryComplete());
                    break;
                default:
                    throw new InvalidOperationException("Unknown logical stage.");
            }
        });
        Task execution = plan.ExecuteAsync(executor, 0, cancellation.Token).AsTask();
        Assert.True(accepted);
        Assert.True(waitStarted);
        Assert.False(execution.IsCompleted);
        Assert.False(notification.IsCompleted);
        Assert.False(published);
        actualEnd!.SetResult();
        await notification;
        if (failSibling)
        {
            Assert.Same(original, await Assert.ThrowsAsync<InvalidOperationException>(() => execution));
        }
        else
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => execution);
        }

        Assert.False(published);
    }

    /// <summary>A cleanup wait immediately ends when precancellation prevented external acceptance.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task WaitWithoutAcceptedOperationIsNoOpAsync()
    {
        using var builder = new PipelineBuilder();
        PipelineStageHandle submit = builder.Add(new LogicalStageKey("Submit"));
        PipelineStageHandle wait = builder.Add(new LogicalStageKey("Wait"), cleanup: true);
        builder.After(wait, submit, PipelineCondition.Always);
        using CompiledPipelinePlan plan = builder.Compile();
        bool accepted = false;
        bool waitStarted = false;
        var executor = new Executor((key, token) =>
        {
            if (key.Id == "Submit")
            {
                accepted = true;
            }
            else
            {
                waitStarted = true;
                Assert.False(accepted);
            }

            Assert.True(token.TryComplete());
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => plan.ExecuteAsync(executor, 0, new CancellationToken(true)).AsTask());
        Assert.True(waitStarted);
        Assert.False(accepted);
    }

    private static async Task NotifyAsync(Task actualEnd, PipelineStageCompletionToken completion)
    {
        await actualEnd;
        Assert.True(completion.TryComplete());
    }

    private sealed class Executor(Action<LogicalStageKey, PipelineStageCompletionToken> action) : IPipelineStageExecutor<int>
    {
        public void Start(LogicalStageKey key, int callSiteId, int context, PipelineStageCompletionToken completion) => action(key, completion);
    }
}

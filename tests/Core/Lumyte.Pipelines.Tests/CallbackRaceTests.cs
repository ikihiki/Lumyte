using System.Runtime.InteropServices;
using Xunit;

namespace Lumyte.Pipelines.Tests;

/// <summary>Bounded callback races and external lifetime ownership.</summary>
public sealed class CallbackRaceTests
{
    /// <summary>Cancellation racing parallel terminal notifications cannot deadlock registration disposal.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task CancellationAndEndRaceDrainsRegistrationAsync()
    {
        for (int iteration = 0; iteration < 128; iteration++)
        {
            var stages = new List<PipelineStageDefinition>();
            var dependencies = new List<PipelineDependency>();
            stages.Add(new PipelineStageDefinition(new LogicalStageKey("a")));
            stages.Add(new PipelineStageDefinition(new LogicalStageKey("b")));
            using var plan = new CompiledPipelinePlan(stages.ToArray(), dependencies.ToArray());
            using var cancellation = new CancellationTokenSource();
            var tokens = new List<PipelineStageCompletionToken>();
            var executor = new Executor((_, token) => tokens.Add(token));
            Task execution = plan.ExecuteAsync(executor, 0, cancellation.Token).AsTask();
            await Task.WhenAll(
                Task.Run(() => cancellation.Cancel()),
                Task.Run(() => Assert.True(tokens[0].TryComplete())),
                Task.Run(() => Assert.True(tokens[1].TryComplete())));
            try
            {
                await execution.WaitAsync(TimeSpan.FromSeconds(5));
            }
            catch (OperationCanceledException)
            {
                Assert.True(execution.IsCanceled);
            }

            Assert.True(execution.IsCompleted);
            plan.Dispose();
            Assert.False(executor.Disposed);
            Assert.False(tokens[0].TryCancel());
        }
    }

    /// <summary>A throw after inline end still waits for another started branch.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task ThrowAfterCompleteStillDrainsSiblingAsync()
    {
        var stages = new List<PipelineStageDefinition>();
        var dependencies = new List<PipelineDependency>();
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("pending")));
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("throwAfterEnd")));
        using var plan = new CompiledPipelinePlan(stages.ToArray(), dependencies.ToArray());
        PipelineStageCompletionToken pending = default;
        var original = new InvalidOperationException("after end");
        var executor = new Executor((key, token) =>
        {
            if (key.Id == "pending")
            {
                pending = token;
                return;
            }

            Assert.True(token.TryComplete());
            throw original;
        });
        Task task = plan.ExecuteAsync(executor, 0).AsTask();
        Assert.False(task.IsCompleted);
        Assert.True(pending.TryComplete());
        Assert.Same(original, await Assert.ThrowsAsync<InvalidOperationException>(() => task));
        Assert.False(executor.Disposed);
    }

    /// <summary>First reported fault is retained even when Start throws after that notification.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task ReportedFailureWinsLaterStartThrowAsync()
    {
        var stages = new List<PipelineStageDefinition>();
        var dependencies = new List<PipelineDependency>();
        stages.Add(new PipelineStageDefinition(new LogicalStageKey("failThenThrow")));
        using var plan = new CompiledPipelinePlan(stages.ToArray(), dependencies.ToArray());
        var first = new ArgumentException("first");
        var later = new InvalidOperationException("later");
        var executor = new Executor((_, token) =>
        {
            Assert.True(token.TryFail(first));
            throw later;
        });
        Assert.Same(first, await Assert.ThrowsAsync<ArgumentException>(() => plan.ExecuteAsync(executor, 0).AsTask()));
    }

    /// <summary>The hot stage representation uses only its two necessary 32-bit fields.</summary>
    [Fact]
    public void StageRecordIsEightBytes()
    {
        Type stageRecord = typeof(CompiledPipelinePlan).Assembly.GetType("Lumyte.Pipelines.StageRecord", throwOnError: true)!;
        Assert.Equal(8, Marshal.SizeOf(stageRecord));
    }

    private sealed class Executor(Action<LogicalStageKey, PipelineStageCompletionToken> action) : IPipelineStageExecutor<int>, IDisposable
    {
        public bool Disposed { get; private set; }

        public void Start(LogicalStageKey key, int callSiteId, int context, PipelineStageCompletionToken completion) => action(key, completion);

        public void Dispose() => Disposed = true;
    }
}

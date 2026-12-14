using Lumyte.Execution;
using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Logical outcomes preserve cancellation, original faults and actual root reservation observation.</summary>
public sealed class OutcomeTests
{
    /// <summary>An already-entered canceled program stays canceled through ValueTask-to-Task and WhenAll consumers.</summary>
    [Fact]
    public void StartedCancellationRetainsTaskCanceledStatus()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("cancel-task");
        using var cancellation = new CancellationTokenSource();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int entered = 0;
        CpuValue<int> output = builder.StageAsync<int, int>("wait", builder.Input, async (value, _) =>
        {
            entered++;
            await release.Task;
            return value;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        using var fixture = new CpuFixture(module);
        Task<int> result = program.ExecuteAsync(10, cancellation.Token).AsTask();
        Task all = Task.WhenAll(result);
        fixture.Until(() => entered == 1);
        cancellation.Cancel();
        Assert.False(result.IsCompleted);
        release.SetResult();
        fixture.Until(() => all.IsCompleted);
        Assert.True(result.IsCanceled);
        Assert.True(all.IsCanceled);
        Assert.ThrowsAny<OperationCanceledException>(() => CpuFixture.Read(all));
        program.Dispose();
    }

    /// <summary>A handler OCE remains the same fault through Task consumers even when that handler cancels the user token.</summary>
    /// <param name="asynchronous">Whether the fault originates in a CPU workflow rather than command.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HandlerCancellationExceptionRemainsFaultedThroughTasks(bool asynchronous)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("fault-task");
        using var cancellation = new CancellationTokenSource();
        var original = new OperationCanceledException("original fault despite requested cancellation");
        CpuValue<int> output;
        if (asynchronous)
        {
            output = builder.StageAsync<int, int>("failure", builder.Input, (_, _) =>
            {
                cancellation.Cancel();
                return ValueTask.FromException<int>(original);
            });
        }
        else
        {
            output = builder.Stage<int, int>("failure", builder.Input, _ =>
            {
                cancellation.Cancel();
                throw original;
            });
        }

        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        using var fixture = new CpuFixture(module);
        ValueTask<int> value = program.ExecuteAsync(10, cancellation.Token);
        fixture.Until(() => value.IsCompleted);
        Assert.True(value.IsFaulted);
        Task<int> result = value.AsTask();
        Task all = Task.WhenAll(result);
        fixture.Until(() => all.IsCompleted);
        Assert.True(result.IsFaulted);
        Assert.True(all.IsFaulted);
        Assert.Same(original, Assert.Throws<OperationCanceledException>(() => CpuFixture.Read(all)));
    }

    /// <summary>Canceling the user token after terminal success cannot reclassify an unobserved successful root.</summary>
    [Fact]
    public void LaterTokenCancellationDoesNotReclassifySuccess()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("success");
        using CompiledCpuPipeline<int, int> program = builder.Build(builder.Input);
        using var cancellation = new CancellationTokenSource();
        using var fixture = new CpuFixture(module);
        ValueTask<int> result = program.ExecuteAsync(10, cancellation.Token);
        fixture.Until(() => result.IsCompleted);
        cancellation.Cancel();
        Assert.True(result.IsCompletedSuccessfully);
        Assert.Equal(10, CpuFixture.Read(result));
    }

    /// <summary>Publishing logical cancellation never automatically observes the accepted root or releases its reservation.</summary>
    [Fact]
    public void CanceledRootCapacityRemainsHeldUntilPublicObservation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("canceled");
        using var cancellation = new CancellationTokenSource();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int entered = 0;
        CpuValue<int> output = builder.StageAsync<int, int>("wait", builder.Input, async (value, _) =>
        {
            entered++;
            await release.Task;
            return value;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        using CpuPipelineBuilder<int> holdScope = module.CreateBuilder<int>("hold");
        using CompiledCpuPipeline<int, int> hold = holdScope.Build(holdScope.Input);
        using CpuPipelineBuilder<int> rejectScope = module.CreateBuilder<int>("reject");
        using CompiledCpuPipeline<int, int> reject = rejectScope.Build(rejectScope.Input);
        using CpuPipelineBuilder<int> probeScope = module.CreateBuilder<int>("probe");
        using CompiledCpuPipeline<int, int> probe = probeScope.Build(probeScope.Input);
        using var fixture = new CpuFixture(module, options: new ExecutionOptions { MaxInFlightRuns = 2, MaxCommands = 2 });
        ValueTask<int> canceled = program.ExecuteAsync(10, cancellation.Token);
        fixture.Until(() => entered == 1);
        cancellation.Cancel();
        release.SetResult();
        fixture.Until(() => canceled.IsCompleted);
        Assert.True(canceled.IsCanceled);
        Assert.Throws<InvalidOperationException>(() => program.Dispose());
        ValueTask<int> retained = hold.ExecuteAsync(20);
        fixture.Until(() => retained.IsCompleted);
        ValueTask<int> rejected = reject.ExecuteAsync(30);
        Assert.Throws<ExecutionQueueFullException>(() => CpuFixture.Read(rejected));
        Assert.ThrowsAny<OperationCanceledException>(() => CpuFixture.Read(canceled));
        Assert.Equal(40, fixture.Wait(probe.ExecuteAsync(40)));
        Assert.Equal(20, CpuFixture.Read(retained));
    }
}

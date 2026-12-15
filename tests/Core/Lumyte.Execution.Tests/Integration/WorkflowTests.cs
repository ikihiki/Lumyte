using Xunit;

namespace Lumyte.Execution.Tests;

/// <summary>Checks async workflow scheduling, completion ownership, and shutdown.</summary>
public sealed partial class WorkflowTests
{
    /// <summary>A suspended operation leaves the only CPU worker available for independent work.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void WaitingWorkflowDoesNotHoldCpuSlot()
    {
        using var fixture = new WorkflowFixture(CpuExecutionMode.ThreadPool);
        using var entered = new ManualResetEventSlim();
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Module.Handler = async (value, _) =>
        {
            entered.Set();
            await ready.Task;
            return await fixture.Module.Cpu.ExecuteAsync(value);
        };

        ValueTask<int> result = fixture.Module.Port.ExecuteAsync(9);
        Assert.True(entered.Wait(TimeSpan.FromSeconds(5)));
        try
        {
            Assert.Equal(6, fixture.Wait(fixture.Module.Cpu.ExecuteAsync(3)));
            Assert.False(result.IsCompleted);
        }
        finally
        {
            ready.TrySetResult();
        }

        Assert.Equal(18, fixture.Wait(result));
    }

    /// <summary>Checks the same contract using actual worker execution.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void NestedWorkflowAndOwnerCommandsDoNotDeadlockThreadPool()
        => NestedWorkflowAndOwnerCommandsDoNotDeadlock(CpuExecutionMode.ThreadPool, OwnerPlacement.Dedicated);

    /// <summary>Previously accepted foreign results resume on the waiting workflow scheduler, including faults.</summary>
    /// <param name="workflow">Whether the foreign operation is a workflow.</param>
    /// <param name="fault">Whether the foreign operation fails.</param>
    [Trait("Execution", "Integration")]
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ForeignResultReturnsToWorkflowScheduler(bool workflow, bool fault)
    {
        using var fixture = new WorkflowFixture();
        using var other = new WorkflowFixture();
        var error = new InvalidOperationException("Foreign failure.");
        other.Module.Handler = (value, _) => fault ? ValueTask.FromException<int>(error) : ValueTask.FromResult(value);
        other.Module.BeforeCommand = () =>
        {
            if (fault)
            {
                throw error;
            }
        };

        ValueTask<int> foreign = workflow ? other.Module.Port.ExecuteAsync(6) : other.Module.Cpu.ExecuteAsync(3);
        int resumed = 0;
        fixture.Module.Handler = async (_, _) =>
        {
            SynchronizationContext? context = SynchronizationContext.Current;
            try
            {
                return await foreign;
            }
            finally
            {
                Assert.Same(context, SynchronizationContext.Current);
                resumed++;
            }
        };

        ValueTask<int> result = fixture.Module.Port.ExecuteAsync(0);
        fixture.Runtime.PumpJobs(1, TimeSpan.FromSeconds(1));
        other.Pump();
        Assert.Equal(0, resumed);
        fixture.Until(() => result.IsCompleted);
        if (fault)
        {
            Assert.Same(error, Assert.Throws<InvalidOperationException>(() => CompletedResult.Read(result)));
        }
        else
        {
            Assert.Equal(6, CompletedResult.Read(result));
        }

        Assert.Equal(1, resumed);
    }
}

using Xunit;

namespace Lumyte.Execution.Tests;

/// <summary>Checks control progress and update fairness on physical owner threads.</summary>
public sealed partial class DedicatedLoopTests
{
    /// <summary>A completed control turn does not reserve the rest of the update period.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void PendingControlsContinueBeforeTheNextPeriodicUpdate()
    {
        using var fixture = new Fixture(new ThreadLoopOptions(TimeSpan.FromSeconds(5), 1, TimeSpan.FromMilliseconds(10)));
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        fixture.Module.BeforeExecute = command =>
        {
            if (command == 1)
            {
                entered.Set();
                Assert.True(release.Wait(TimeSpan.FromSeconds(5)));
            }
        };
        fixture.Start();
        Assert.True(fixture.Module.Updated.Wait(TimeSpan.FromSeconds(5)));
        ValueTask<int> first = fixture.Module.Port.ExecuteAsync(1);
        try
        {
            Assert.True(entered.Wait(TimeSpan.FromSeconds(5)));
            ValueTask<int> second = fixture.Module.Port.ExecuteAsync(2);
            release.Set();

            // Observe owner completion directly. AsTask/WhenAll would additionally wait for
            // asynchronous adapter callbacks on the shared ThreadPool, not control progress.
            Assert.True(SpinWait.SpinUntil(() => first.IsCompleted && second.IsCompleted, TimeSpan.FromSeconds(2)));
            Assert.Equal(new[] { 1, 2 }, new[] { CompletedResult.Read(first), CompletedResult.Read(second) });
            Assert.Equal(new[] { 1, 2 }, fixture.Module.Executed.Select(static item => item.Command));
        }
        finally
        {
            release.Set();
        }
    }

    /// <summary>Once a handler crosses an update deadline, queued controls yield to that update.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void DueUpdatesRunWhileControlsRemainQueued()
    {
        using var fixture = new Fixture(new ThreadLoopOptions(TimeSpan.FromMilliseconds(10), 64, TimeSpan.FromMilliseconds(2)));
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        fixture.Module.BeforeExecute = command =>
        {
            if (command == 1)
            {
                entered.Set();
                Assert.True(release.Wait(TimeSpan.FromSeconds(5)));
            }
        };
        fixture.Start();
        Assert.True(fixture.Module.Updated.Wait(TimeSpan.FromSeconds(5)));
        Task<int> first = fixture.Module.Port.ExecuteAsync(1).AsTask();
        try
        {
            Assert.True(entered.Wait(TimeSpan.FromSeconds(5)));
            Task<int>[] remaining = Enumerable.Range(2, 8).Select(command => fixture.Module.Port.ExecuteAsync(command).AsTask()).ToArray();
            Thread.Sleep(40);
            release.Set();
            fixture.Wait(first);
            fixture.Wait(Task.WhenAll(remaining));
            (int Command, int Updates)[] executed = fixture.Module.Executed.ToArray();
            Assert.Equal(Enumerable.Range(1, 9), executed.Select(static item => item.Command));
            Assert.True(executed[1].Updates > executed[0].Updates);
        }
        finally
        {
            release.Set();
        }
    }

    /// <summary>Gate notifications wake an owner whose commands and periodic update are both blocked.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void OpeningAGateWakesAnIdleOwner()
    {
        using var fixture = new Fixture(new ThreadLoopOptions(TimeSpan.FromSeconds(5), 1, TimeSpan.FromMilliseconds(10)), gated: true);
        fixture.Start();
        Task<int> result = fixture.Module.Port.ExecuteAsync(1).AsTask();
        Assert.False(result.IsCompleted);
        fixture.Module.Gate!.Open();
        Assert.Equal(1, fixture.Wait(result, TimeSpan.FromSeconds(2)));
        Assert.True(fixture.Module.Updated.Wait(TimeSpan.FromSeconds(2)));
    }

    /// <summary>Token cancellation wakes gate-blocked single commands and batches without another notification.</summary>
    /// <param name="batched">Whether cancellation applies to a submitted batch.</param>
    [Trait("Execution", "Integration")]
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CancellationWakesAnOwnerWhileItsGateRemainsClosed(bool batched)
    {
        using var fixture = new Fixture(new ThreadLoopOptions(TimeSpan.FromSeconds(5), 1, TimeSpan.FromMilliseconds(10)), gated: true);
        using var cancellation = new CancellationTokenSource();
        using var batch = new CommandBatch(1);
        fixture.Start();
        CommandRun? run = null;
        Task completion;
        if (batched)
        {
            batch.Add(fixture.Module.Port, 1);
            Assert.True(fixture.Runtime.Submit(batch, out run, cancellation.Token) == CommandEnqueueStatus.Accepted);
            completion = run!.Completion;
        }
        else
        {
            completion = fixture.Module.Port.ExecuteAsync(1, cancellation.Token).AsTask();
        }

        try
        {
            fixture.Wait(fixture.Module.Probe.ExecuteAsync(0).AsTask());

            // Let the owner consume the admission signal and park with the gate still closed.
            Thread.Sleep(20);
            Assert.False(completion.IsCompleted);
            cancellation.Cancel();
            Assert.ThrowsAny<OperationCanceledException>(() => fixture.Wait(completion, TimeSpan.FromSeconds(2)));
            Assert.Empty(fixture.Module.Executed);
        }
        finally
        {
            if (run?.IsCompleted == true)
            {
                run.Dispose();
            }
        }
    }
}

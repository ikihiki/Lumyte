using System.Collections.Concurrent;
using Xunit;

namespace Lumyte.Execution.Tests;

/// <summary>Checks actual admission, ownership, lifecycle, cancellation, and retained capacity.</summary>
public sealed partial class RuntimeTests
{
    /// <summary>Unprepared and wrong-host operations are rejected.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void PreparationAndFixedHostAreRequired()
    {
        var unprepared = new ExecutionRuntime([new RecordingModule()]);
        Assert.Throws<InvalidOperationException>(() => unprepared.StartAsync());
        using var fixture = new ExecutionFixture();
        Assert.Throws<InvalidOperationException>(() => fixture.Runtime.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.Cooperative, 1, new ExecutionOptions()));
        Task worker = Task.Run(() => Assert.Throws<InvalidOperationException>(() => fixture.Runtime.PumpJobs(1, TimeSpan.FromMilliseconds(1))));
        fixture.Wait(worker);
    }

    /// <summary>A failed cleanup is retried on the original owner without restarting resources.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void FailedCleanupKeepsOwnerForRetry()
    {
        using var fixture = new ExecutionFixture(OwnerPlacement.Dedicated);
        fixture.Module.FailCleanupOnce = true;
        fixture.Start();
        int owner = fixture.Module.OwnerThread;
        Assert.Throws<InvalidOperationException>(() => fixture.Wait(fixture.Runtime.StopAsync().AsTask()));
        fixture.Wait(fixture.Runtime.StopAsync().AsTask());
        Assert.Equal(2, fixture.Module.CleanupCalls);
        Assert.Equal(owner, fixture.Module.CleanupThread);
        Assert.Equal(ExecutionStatus.Stopped, fixture.Runtime.Status);
    }

    /// <summary>A cancellation after start preserves the actual result and does not complete early.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void CancellationAfterStartRetainsActualResult()
    {
        using var fixture = new ExecutionFixture(OwnerPlacement.Dedicated);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        fixture.Module.BeforeExecute = _ =>
        {
            entered.Set();
            if (!release.Wait(TimeSpan.FromSeconds(5)))
            {
                throw new TimeoutException();
            }
        };
        fixture.Start();
        using var cancellation = new CancellationTokenSource();
        ValueTask<int> result = fixture.Module.Port.ExecuteAsync(5, cancellation.Token);
        Assert.True(entered.Wait(TimeSpan.FromSeconds(5)));
        cancellation.Cancel();
        Assert.False(result.IsCompleted);
        release.Set();
        Assert.Equal(10, fixture.Wait(result));
    }

    /// <summary>Concurrent producers preserve each producer's order on one physical owner.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void MultipleProducersDoNotLoseCommands()
    {
        using var fixture = new ExecutionFixture(OwnerPlacement.Dedicated, new ExecutionOptions { MaxInFlightRuns = 512 });
        fixture.Start();
        var results = new ConcurrentBag<ValueTask<int>>();
        var producers = Task.WhenAll(Enumerable.Range(0, 4).Select(producer => Task.Run(() =>
        {
            for (int i = 0; i < 50; i++)
            {
                results.Add(fixture.Module.Port.ExecuteAsync((producer * 50) + i));
            }
        })));
        fixture.Wait(producers);
        fixture.Until(() => results.All(result => result.IsCompleted));
        foreach (ValueTask<int> result in results)
        {
            CompletedResult.Read(result);
        }

        int[] executed = fixture.Module.Executed.ToArray();
        Assert.Equal(200, executed.Length);
        Assert.Equal(200, executed.Distinct().Count());
        for (int producer = 0; producer < 4; producer++)
        {
            Assert.Equal(Enumerable.Range(producer * 50, 50), executed.Where(value => value / 50 == producer));
        }
    }

    /// <summary>Periodic updates run directly without an external producer loop.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void DedicatedOwnerDrivesUpdatesIndependently()
    {
        using var fixture = new ExecutionFixture(OwnerPlacement.Dedicated);
        fixture.Start();
        Assert.NotEqual(Environment.CurrentManagedThreadId, fixture.Module.OwnerThread);
        fixture.Until(() => fixture.Module.Updates >= 3);
        Assert.Empty(fixture.Module.Executed);
    }
}

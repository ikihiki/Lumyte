using System.Collections.Concurrent;
using Xunit;

namespace Lumyte.Signals.Tests;

/// <summary>Checks asynchronous conversion, latest-operation publication and owned cancellation.</summary>
public sealed partial class AsyncTests
{
    /// <summary>Checks all asynchronous publication paths can synchronously deliver to a different thread.</summary>
    /// <param name="transition">The state transition to publish.</param>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Integration")]
    [Theory]
    [InlineData("completion")]
    [InlineData("reload")]
    [InlineData("cancel")]
    public async Task PublicationReleasesTheGraphBeforeSchedulingAsync(string transition)
    {
        var pending = new TaskCompletionSource<int>();
        int calls = 0;
        using AsyncSignal<int> signal = Signal.FromAsync(() => ++calls == 1 && transition == "reload" ? Task.FromResult(1) : pending.Task);
        var scheduler = new SynchronousThreadScheduler();
        var statuses = new ConcurrentQueue<AsyncSignalStatus>();
        using SignalEffect effect = Signal.Effect(() => statuses.Enqueue(signal.Value.Status), scheduler);
        if (transition == "completion")
        {
            pending.SetResult(7);
            Assert.Equal(7, (await signal.Completion.WaitAsync(TimeSpan.FromSeconds(10))).Result);
        }
        else if (transition == "reload")
        {
            Task<AsyncSignalState<int>> completion = signal.ReloadAsync();
            Assert.Equal(AsyncSignalStatus.Pending, signal.Value.Status);
            pending.SetResult(7);
            Assert.Equal(7, (await completion.WaitAsync(TimeSpan.FromSeconds(10))).Result);
        }
        else
        {
            signal.Cancel();
            Assert.Equal(AsyncSignalStatus.Canceled, (await signal.Completion).Status);
            pending.SetResult(7);
        }

        Assert.Null(effect.Failure);
        Assert.True(scheduler.Deliveries > 0);
        Assert.Equal(signal.Value.Status, statuses.Last());
    }
}

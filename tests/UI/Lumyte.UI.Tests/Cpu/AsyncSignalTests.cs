using Lumyte.Signals;
using Xunit;
using static Lumyte.UI.Controls.Compose;

namespace Lumyte.UI.Tests;

/// <summary>Checks asynchronous conversion uses the surface's ordinary owner delivery boundary.</summary>
public sealed partial class AsyncSignalTests
{
    /// <summary>Checks a completion queues UI work and reconstructs the declaration on delivery.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task CompletionUsesTheSurfaceDispatcherAsync()
    {
        var pending = new TaskCompletionSource<string>();
        using AsyncSignal<string> signal = Signal.FromAsync(() => pending.Task);
        Computed<string?> caption = Signal.Computed(() => signal.Value.HasValue ? signal.Value.Result : "loading");
        var dispatcher = new Dispatcher();
        using var surface = new UiSurface(Button(automationName: caption), dispatcher);
        Lumyte.UI.Widget before = surface.Root;
        Assert.Equal("loading", before.AutomationName);
        pending.SetResult("ready");
        await signal.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Same(before, surface.Root);
        dispatcher.Drain();
        Assert.NotSame(before, surface.Root);
        Assert.Equal("ready", surface.Root.AutomationName);
        Assert.Equal("loading", before.AutomationName);
    }
}

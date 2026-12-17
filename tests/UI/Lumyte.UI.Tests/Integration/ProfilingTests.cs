using System.Diagnostics.Tracing;
using Lumyte.Signals;
using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class ProfilingTests
{
    /// <summary>Checks signal counters count queued jobs and sequential threads inherit no synchronous parent.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task SignalsAndSequentialThreadsDoNotRetainParentsAsync()
    {
        using var listener = new Capture((EventKeywords)6);
        var width = Signal.Create<float?>(20);
        using var surface = new UiSurface(Rectangle(width: width));
        surface.SetViewport(new(100, 100));
        surface.UpdateLayout();
        width.Value = 30;
        listener.Events.Clear();
        surface.UpdateTree();
        Assert.True(Counter(listener, 801) > 0);
        listener.Events.Clear();
        await Task.Run(surface.UpdateTree);
        EventWrittenEventArgs begin = Assert.Single(listener.Events, e => e.EventId == 1 && (int)e.Payload![4]! == 1);
        Assert.Equal(0L, begin.Payload![3]);
    }
}

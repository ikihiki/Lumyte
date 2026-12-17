using System.Numerics;
using Lumyte.Signals;
using Xunit;
using static Lumyte.UI.Charts.Compose;

namespace Lumyte.UI.Charts.Tests;

/// <summary>Checks two-contact pinch, capture lifetimes and transitions back to one-contact panning.</summary>
public sealed class ChartTouchNavigationTests
{
    private static readonly ChartViewport _initial = new(0, 10, 0, 20);

    /// <summary>Both concrete charts support pinch followed by continuous one-finger pan without a range jump.</summary>
    /// <param name="scatter">Whether to mount a scatter chart.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PinchAndRemainingFingerPan(bool scatter)
    {
        using UiSurface surface = Create(scatter, new());
        Send(surface, 1, UiPointerPhase.Down, 50, 50);
        Send(surface, 2, UiPointerPhase.Down, 150, 50);
        Send(surface, 1, UiPointerPhase.Move, 0, 50);
        surface.UpdateLayout();
        Send(surface, 2, UiPointerPhase.Move, 200, 50);
        surface.UpdateLayout();
        Assert.Equal(new ChartViewport(2.5, 7.5, 5, 15), Range(surface));
        Send(surface, 2, UiPointerPhase.Up, 200, 50);
        Assert.Equal(new ChartViewport(2.5, 7.5, 5, 15), Range(surface));
        Send(surface, 1, UiPointerPhase.Move, 20, 50);
        Assert.Equal(new ChartViewport(2, 7, 5, 15), Range(surface));
        Send(surface, 1, UiPointerPhase.Up, 20, 50);
        ChartViewport settled = Range(surface);
        Send(surface, 1, UiPointerPhase.Move, 100, 50);
        Assert.Equal(settled, Range(surface));
    }

    /// <summary>Pinch zoom uses its own independent axis mask even when panning is disabled.</summary>
    [Fact]
    public void PinchSupportsXAxisOnlyWithoutPan()
    {
        using UiSurface surface = Create(false, new(ChartNavigationAxes.None, ChartNavigationAxes.X));
        Send(surface, 1, UiPointerPhase.Down, 50, 50);
        Send(surface, 2, UiPointerPhase.Down, 150, 50);
        Send(surface, 1, UiPointerPhase.Move, 0, 50);
        Send(surface, 2, UiPointerPhase.Move, 200, 50);
        Assert.Equal(new ChartViewport(2.5, 7.5, 0, 20), Range(surface));
    }

    /// <summary>Canceling either touch releases the complete gesture, and a fresh contact can start again.</summary>
    [Fact]
    public void CancelEndsBothContacts()
    {
        using UiSurface surface = Create(false, new());
        Send(surface, 1, UiPointerPhase.Down, 50, 50);
        Send(surface, 2, UiPointerPhase.Down, 150, 50);
        Send(surface, 1, UiPointerPhase.Cancel, 0, 0);
        Send(surface, 2, UiPointerPhase.Move, 200, 50);
        Assert.Equal(_initial, Range(surface));
        Send(surface, 3, UiPointerPhase.Down, 100, 50);
        Send(surface, 3, UiPointerPhase.Move, 140, 50);
        Assert.Equal(new ChartViewport(-2, 8, 0, 20), Range(surface));
    }

    /// <summary>Coincident contacts and extra contacts do not produce invalid ranges.</summary>
    [Fact]
    public void CoincidentAndThirdContactsAreSafe()
    {
        using UiSurface surface = Create(false, new());
        Send(surface, 1, UiPointerPhase.Down, 100, 50);
        Send(surface, 2, UiPointerPhase.Down, 100, 50);
        Assert.True(Send(surface, 3, UiPointerPhase.Down, 150, 50));
        Send(surface, 2, UiPointerPhase.Move, 120, 50);
        Assert.Equal(_initial, Range(surface));
        Send(surface, 2, UiPointerPhase.Move, 140, 50);
        Assert.True(Range(surface).MaximumX - Range(surface).MinimumX < 10);
    }

    /// <summary>Controlled declaration regeneration keeps both captured contacts.</summary>
    [Fact]
    public void SignalEchoKeepsPinchAlive()
    {
        var bounds = Signal.Create(_initial);
        using var surface = new UiSurface(() => LineChart(viewport: bounds.Value, navigation: new ChartNavigation(), onViewportChanged: viewport => bounds.Value = viewport));
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        Send(surface, 1, UiPointerPhase.Down, 50, 50);
        Send(surface, 2, UiPointerPhase.Down, 150, 50);
        Send(surface, 1, UiPointerPhase.Move, 0, 50);
        surface.UpdateLayout();
        Send(surface, 2, UiPointerPhase.Move, 200, 50);
        surface.UpdateLayout();
        Assert.Equal(new ChartViewport(2.5, 7.5, 5, 15), bounds.Value);
        Assert.Equal(bounds.Value, Range(surface));
    }

    /// <summary>Touch navigation takes priority over parent scrolling only when navigation is enabled.</summary>
    /// <param name="enabled">Whether the chart owns touch gestures.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ParentScrollNegotiation(bool enabled)
    {
        using var controller = new ScrollController();
        using var surface = new UiSurface(Lumyte.UI.CoreCompose.ScrollView(controller: controller, height: 100)[
            LineChart(viewport: _initial, navigation: enabled ? new ChartNavigation() : null, width: 200, height: 300)]);
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        Send(surface, 1, UiPointerPhase.Down, 100, 50);
        Send(surface, 1, UiPointerPhase.Move, 100, 20);
        surface.UpdateLayout();
        LineChartElement line = Nodes(surface.RootElement).OfType<LineChartElement>().Single();
        if (enabled)
        {
            Assert.Equal(0, controller.Offset);
            Assert.True(line.Viewport!.MinimumY < 0);
        }
        else
        {
            Assert.True(controller.Offset > 0);
            Assert.Equal(_initial, line.Viewport);
        }
    }

    /// <summary>Focus loss terminates both contacts before accepting a new gesture.</summary>
    [Fact]
    public void FocusLossCancelsAllTouches()
    {
        using UiSurface surface = Create(false, new());
        Send(surface, 1, UiPointerPhase.Down, 50, 50);
        Send(surface, 2, UiPointerPhase.Down, 150, 50);
        surface.Dispatch(new UiFocusLostInput());
        Send(surface, 1, UiPointerPhase.Move, 0, 50);
        Send(surface, 2, UiPointerPhase.Move, 200, 50);
        Assert.Equal(_initial, Range(surface));
    }

    private static IEnumerable<UiElement> Nodes(UiElement node)
    {
        yield return node;
        foreach (UiElement child in node.Children)
        {
            foreach (UiElement descendant in Nodes(child))
            {
                yield return descendant;
            }
        }
    }

    private static UiSurface Create(bool scatter, ChartNavigation options)
    {
        var surface = new UiSurface(scatter ? ScatterChart(viewport: _initial, navigation: options) : LineChart(viewport: _initial, navigation: options));
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        return surface;
    }

    private static bool Send(UiSurface surface, long id, UiPointerPhase phase, float x, float y) => surface.Dispatch(new UiPointerInput(id, phase, new Vector2(x, y)) { Device = UiPointerDevice.Touch });

    private static ChartViewport Range(UiSurface surface) => (surface.RootElement is LineChartElement line ? line.Viewport : ((ScatterChartElement)surface.RootElement).Viewport)!;
}

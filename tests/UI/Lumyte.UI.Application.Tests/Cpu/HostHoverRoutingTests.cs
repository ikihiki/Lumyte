using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Input.Abstractions;
using Lumyte.Platform.Tests;
using Lumyte.UI.Charts;
using Lumyte.UI.Media;
using Xunit;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks production host hover handoff independently of press ownership.</summary>
public sealed partial class WheelHostRoutingTests
{
    /// <summary>Moving outside every target removes the old chart's hover.</summary>
    [Fact]
    public void HoverClearsOutsideHostTarget()
    {
        using var host = new Host();
        Inspect(host);
        Assert.False(host.Move(new(50, 50)));
        Assert.NotNull(((LineChartElement)host.Surface.RootElement).Selection);
        Assert.False(host.Move(new(150, 150)));
        Assert.Null(((LineChartElement)host.Surface.RootElement).Selection);
    }

    /// <summary>Changing native origins notifies the previous surface even without pointer capture.</summary>
    [Fact]
    public void HoverClearsWhenMovingBetweenSurfaces()
    {
        using var host = new Host();
        Inspect(host);
        using var window = (TestWindow)host.Platform.CreateWindow(new() { ClientSize = new(100, 100) });
        window.Show();
        host.Platform.PumpEvents();
        var origin = new InputWindowId(Guid.NewGuid());
        host.Source.Windows.Add(window.Id, origin);
        using var second = new UiSurface(Lumyte.UI.CoreCompose.Panel());
        second.SetViewport(new(100, 100));
        second.UpdateLayout();
        host.Router.Attach(window, second);
        try
        {
            host.Move(new(50, 50));
            Assert.NotNull(((LineChartElement)host.Surface.RootElement).Selection);
            Assert.False(host.Send(new MouseMoveData(new(50, 50)), origin: origin));
            Assert.Null(((LineChartElement)host.Surface.RootElement).Selection);
        }
        finally
        {
            host.Router.Detach(second);
        }
    }

    /// <summary>Disconnecting a hover-only mouse clears values without requiring a pressed series.</summary>
    [Fact]
    public void HoverClearsOnDeviceDisconnect()
    {
        using var host = new Host();
        Inspect(host);
        host.Move(new(50, 50));
        Assert.NotNull(((LineChartElement)host.Surface.RootElement).Selection);
        host.Send(new DeviceDisconnectedData());
        Assert.Null(((LineChartElement)host.Surface.RootElement).Selection);
    }

    /// <summary>Delegated dispatch receives the exact old surface for non-positional hover loss.</summary>
    [Fact]
    public void HoverExitKeepsExplicitSurfaceThroughDispatcher()
    {
        using var host = new Host(attach: false);
        Inspect(host);
        var exited = new List<UiSurface>();
        var router = new UiHostInputRouter(host.Source, host.Source, (surface, inputOrigin, device, input) =>
        {
            if (input is UiPointerPresenceLostInput)
            {
                exited.Add(surface);
            }

            return surface.Dispatch(input);
        });
        router.Attach(host.Window, host.Surface);
        using var window = (TestWindow)host.Platform.CreateWindow(new() { ClientSize = new(100, 100) });
        window.Show();
        host.Platform.PumpEvents();
        var origin = new InputWindowId(Guid.NewGuid());
        host.Source.Windows.Add(window.Id, origin);
        using var second = new UiSurface(Lumyte.UI.CoreCompose.Panel());
        second.SetViewport(new(100, 100));
        second.UpdateLayout();
        router.Attach(window, second);
        try
        {
            router.Dispatch(new(new(1), 1, default, new MouseMoveData(new(50, 50))) { WindowId = host.Origin, StateWindowId = host.Origin });
            Assert.NotNull(((LineChartElement)host.Surface.RootElement).Selection);
            router.Dispatch(new(new(1), 2, default, new MouseMoveData(new(50, 50))) { WindowId = origin, StateWindowId = origin });
            Assert.Same(host.Surface, Assert.Single(exited));
            Assert.Null(((LineChartElement)host.Surface.RootElement).Selection);
        }
        finally
        {
            router.Detach(second);
            router.Detach(host.Surface);
        }
    }

    private static void Inspect(Host host)
    {
        var series = new ChartSeries("data", "Data", new ChartPoint[] { new(0, 0), new(5, 5), new(10, 10) }, new(0, 0, 1, 1));
        host.Surface.Rebuild(Charts.Compose.LineChart(viewport: new ChartViewport(0, 10, 0, 10), series: new[] { series }, inspection: new ChartInspection(new HoverLabels())));
        host.Surface.UpdateLayout();
    }

    private sealed class HoverLabels : ITextLayoutProvider
    {
        public TextLayout2D CreateLayout(string value, float maximumWidth, Lumyte.UI.Styling.TextStyle? style = null)
        {
            var bounds = new Rect2D(0, 0, Math.Min(20, maximumWidth), 8);
            return TextLayout2D.FromDrawings(value, bounds, bounds, 1, Array.Empty<TextDrawing2D>());
        }
    }
}

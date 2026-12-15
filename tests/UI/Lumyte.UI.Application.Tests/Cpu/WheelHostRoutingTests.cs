using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Windowing;
using Xunit;

namespace Lumyte.UI.Application.Tests;

/// <summary>Exercises the production application's ordered wheel routing, not the legacy sample router.</summary>
public sealed partial class WheelHostRoutingTests
{
    /// <summary>Captured drags preserve real outside coordinates and re-entry rather than using an inside-test sentinel.</summary>
    [Fact]
    public void CapturedMovesKeepOutsideAndReentryCoordinates()
    {
        var events = new List<UiPointerInput>();
        using var host = new Host(pointerEvents: events);
        Assert.True(host.Mouse(true, new(50, 40)));
        events.Clear();
        Assert.True(host.Move(new(130, 140)));
        Assert.True(host.Move(new(160, 150)));
        Assert.True(host.Move(new(70, 60)));
        Assert.Equal(new Vector2[] { new(130, 140), new(160, 150), new(70, 60) }, events.Select(input => input.Position));
        Assert.True(host.Mouse(false, new(70, 60)));
    }

    /// <summary>Wheel requires paired acquisition coordinates, not cached positions or DPI-scaled points.</summary>
    [Fact]
    public void WheelRequiresEventPositionAndMapsHostedCoordinatesOnce()
    {
        var events = new List<UiWheelInput>();
        using var host = new Host(attach: false, wheelEvents: events);
        host.Window.Change(host.Window.State with { Scale = new(2, 3), PixelSize = new(200, 300) });
        using var windows = new WindowSystem(host.Platform);
        WindowNode root = windows.Attach(host.Window, WindowRole.Normal, WindowOwnership.Borrowed);
        WindowNode child = windows.CreateHostedWindow(new() { Parent = root, Bounds = new(10, 20, 30, 40) });
        child.Show();
        windows.Update();
        host.Surface.SetViewport(child.ClientSize);
        host.Surface.UpdateLayout();
        host.Router.Attach(child, host.Surface);
        Assert.True(host.Surface.Dispatch(new UiWheelInput(new(5, 6), new(0, -20))), $"Local surface root size {host.Surface.RootElement.Size}; child viewport {child.ClientSize}");
        events.Clear();
        Assert.True(host.Wheel(new(15, 26), new(0, 0.5f)), $"Root {root.ClientSize}; child {child.ClientSize}; window {host.Window.State}");
        Assert.Equal(new Vector2(5, 6), Assert.Single(events).Position);
        Assert.Equal(new Vector2(0, -20), events[0].Delta);
        Assert.False(host.Send(new MouseWheelData(new(0, 1))));
        Assert.False(host.Wheel(new(5, 5), new(0, 1)));
        host.Send(new FocusData(false));
        Assert.False(host.Send(new MouseWheelData(new(0, 1))));
        Assert.Single(events);
    }

    /// <summary>Both initial and captured touch input preserve device metadata and outside coordinates.</summary>
    [Fact]
    public void CapturedTouchPreservesDeviceAndOutsideCoordinates()
    {
        var events = new List<UiPointerInput>();
        using var host = new Host(pointerEvents: events);
        Assert.True(host.Send(new TouchData(new(17), TouchPhase.Began, new(50, 40), null)));
        Assert.True(host.Send(new TouchData(new(17), TouchPhase.Moved, new(130, 140), null)));
        Assert.Equal(new Vector2(130, 140), events[^1].Position);
        Assert.All(events, input => Assert.Equal(UiPointerDevice.Touch, input.Device));
        Assert.True(host.Send(new TouchData(new(17), TouchPhase.Ended, new(70, 60), null)));
        Assert.Equal(UiPointerDevice.Touch, events[^1].Device);
    }
}

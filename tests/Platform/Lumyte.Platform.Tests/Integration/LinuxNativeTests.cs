using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Platform.Linux;
using Lumyte.Windowing.Abstractions;
using Xunit;

namespace Lumyte.Platform.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class LinuxNativeTests
{
    /// <summary>Checks popup creation rejects missing owners and activating policies before allocation.</summary>
    [LinuxFact]
    public void PopupRequiresOwnerAndPreservedFocus()
    {
        using var platform = new LinuxPlatform();
        using IWindow owner = platform.CreateWindow(new WindowDescriptor());
        Assert.Throws<ArgumentException>(() => platform.CreateWindow(new WindowDescriptor { Kind = WindowKind.Popup, Activation = WindowActivation.PreserveFocus }));
        Assert.Throws<ArgumentException>(() => platform.CreateWindow(new WindowDescriptor { Kind = WindowKind.Popup, Owner = owner }));
        using IWindow popup = platform.CreateWindow(new WindowDescriptor { Kind = WindowKind.Popup, Owner = owner, Activation = WindowActivation.PreserveFocus });
        Assert.Equal(owner.Id, popup.State.Owner);
    }

    /// <summary>Checks observed dimensions and native retention across deferred closure.</summary>
    [LinuxFact]
    public void X11WindowShowsResizesAndClosesAfterRetentionRelease()
    {
        using var platform = new LinuxPlatform();
        using IWindow window = platform.CreateWindow(new WindowDescriptor());
        LinuxWindow native = Assert.IsType<LinuxWindow>(window);
        Assert.NotEqual(0, native.XDisplay);
        Assert.NotEqual((nuint)0, native.XWindow);
        window.Show();
        PumpUntil(platform, () => window.State.IsVisible);
        window.Resize(new Vector2(400, 300));
        PumpUntil(platform, () => window.State.PixelSize == new WindowPixelSize(400, 300));
        using IDisposable retained = window.RetainNativeTarget();
        var results = new List<WindowRequestResult>();
        window.RequestCompleted += results.Add;
        WindowRequestId close = window.Close();
        platform.PumpEvents();
        Assert.Equal(WindowLifetime.Closing, window.State.Lifetime);
        Assert.Throws<InvalidOperationException>(window.Dispose);
        retained.Dispose();
        PumpUntil(platform, () => window.State.Lifetime == WindowLifetime.Closed);
        Assert.Single(results, r => r.Request == close && r.Status == WindowRequestStatus.Applied);
    }

    /// <summary>Checks native child ownership and optional input source registration.</summary>
    [LinuxFact]
    public void X11NativeOwnersAndInputAcquisitionUsePlatformContracts()
    {
        using var platform = new LinuxPlatform();
        using IWindow owner = platform.CreateWindow(new WindowDescriptor());
        using IWindow popup = platform.CreateWindow(new WindowDescriptor
        {
            Owner = owner,
            Kind = WindowKind.Popup,
            Activation = WindowActivation.PreserveFocus,
        });
        var results = new List<WindowRequestResult>();
        owner.RequestCompleted += results.Add;
        owner.Close();
        platform.PumpEvents();
        Assert.Equal(WindowRequestStatus.Denied, Assert.Single(results).Status);
        using IInputSource source = platform.CreateInputSource();
        var registry = new Registry();
        source.Initialize(registry);
        source.Update();
        Assert.Equal(new[] { InputDeviceKind.Keyboard, InputDeviceKind.Mouse }, registry.Devices.Select(d => d.Descriptor.Kind));
        Assert.Throws<InvalidOperationException>(() => platform.CreateInputSource());
        source.Shutdown();
        foreach (IInputDevice device in registry.Devices)
        {
            device.Dispose();
        }
    }
}

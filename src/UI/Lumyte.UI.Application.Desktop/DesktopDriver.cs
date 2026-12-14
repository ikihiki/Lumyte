using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Lumyte.Platform.Abstractions;
using Lumyte.Platform.Linux;
using Lumyte.Platform.TextInput.Abstractions;
using Lumyte.Platform.Windows;
using Lumyte.Platform.Windows.TextInput;
using Lumyte.Windowing.Abstractions;

namespace Lumyte.UI.Application.Desktop;

internal sealed class DesktopDriver : UiPlatformApplicationDriver
{
    private WindowsFrameWaiter? _frameWaiter;

    internal override bool NativeWindows => true;

    internal override bool IsQuitRequested => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763) && Platform is WindowsPlatform { IsQuitRequested: true };

    internal override void WaitForWork(UiApplicationDispatcher dispatcher, TimeSpan timeout)
    {
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
        {
            _frameWaiter ??= new();
            dispatcher.WaitForWork(timeout, _frameWaiter.Wait);
        }
        else
        {
            base.WaitForWork(dispatcher, timeout);
        }
    }

    internal override void EndOwnerWait()
    {
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
        {
            _frameWaiter?.Dispose();
        }

        _frameWaiter = null;
    }

    protected override ValueTask<(IPlatform Platform, ITextInputService? Text)> CreatePlatformAsync(bool textInput, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
        {
            var platform = new WindowsPlatform();
            try
            {
                return ValueTask.FromResult<(IPlatform, ITextInputService?)>((platform, null));
            }
            catch
            {
                platform.Dispose();
                throw;
            }
        }

        if (OperatingSystem.IsLinux())
        {
            return ValueTask.FromResult<(IPlatform, ITextInputService?)>((new LinuxPlatform(), null));
        }

        throw new UiApplicationException("platform-unavailable");
    }

    protected override ValueTask<ITextInputService?> CreateTextServiceAsync(IPlatform platform, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ITextInputService? text = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763) && platform is WindowsPlatform windows ? new WindowsTextInputService(windows) : null;
        return ValueTask.FromResult(text);
    }

    protected override bool SupportsFrameOverlap(IGraphicDevice device) => device.Caps.SupportsFrameOverlap;

    protected override IGraphicsSurface CreateGraphicsSurface(IGraphicDevice device, IWindow window)
    {
        return (device, window) switch
        {
            (Direct3D12Device graphics, WindowsWindow native) when OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763) => graphics.CreateSurface(native.Hwnd),
            (VulkanDevice graphics, WindowsWindow native) when OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763) => graphics.CreateWin32Surface(native.HInstance, native.Hwnd),
            (VulkanDevice graphics, LinuxWindow native) when OperatingSystem.IsLinux() => graphics.CreateXlibSurface(native.XDisplay, native.XWindow),
            (WgpuDevice graphics, WindowsWindow native) when OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763) => graphics.CreateSurface(Ahjo.Wgpu.SurfaceSource.WindowsHwnd(native.HInstance, native.Hwnd)),
            (WgpuDevice graphics, LinuxWindow native) when OperatingSystem.IsLinux() => graphics.CreateSurface(Ahjo.Wgpu.SurfaceSource.XlibWindow(native.XDisplay, native.XWindow)),
            _ => throw new UiApplicationException("platform-unavailable"),
        };
    }

    protected override void PumpGraphicsEvents(IGraphicDevice? device)
    {
        if (device is WgpuDevice graphics)
        {
            graphics.ProcessEvents();
        }
    }
}

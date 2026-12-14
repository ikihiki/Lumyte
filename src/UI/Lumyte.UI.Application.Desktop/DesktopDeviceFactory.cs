using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Hosting;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;

namespace Lumyte.UI.Application.Desktop;

internal sealed class DesktopDeviceFactory : IGraphicsDeviceFactory
{
    private readonly IUiDispatcher _dispatcher;

    public DesktopDeviceFactory(IUiDispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        _dispatcher = dispatcher;
    }

    public async ValueTask<IGraphicsDeviceOwner> CreateAsync(CancellationToken cancellationToken = default)
    {
        IGraphicDevice device = _dispatcher.CheckAccess() ? CreateDevice() : await _dispatcher.InvokeAsync<IGraphicDevice>(CreateDevice, cancellationToken);
        return new Owner(device, _dispatcher);
    }

    private static IGraphicDevice CreateDevice() => Environment.GetEnvironmentVariable("LUMYTE_UI_GRAPHICS_BACKEND") switch
    {
        null or "" or "Wgpu" => WgpuDevice.Create(),
        "Direct3D12" when OperatingSystem.IsWindows() => Direct3D12Device.Create(new()),
        "Vulkan" when OperatingSystem.IsWindows() || OperatingSystem.IsLinux() => VulkanDevice.Create(new VulkanDeviceDesc
        {
            EnablePresentation = true,
            InstanceExtensions = [OperatingSystem.IsWindows() ? "VK_KHR_win32_surface" : "VK_KHR_xlib_surface"],
        }),
        _ => throw new UiApplicationException("graphics-backend-unavailable"),
    };

    private sealed class Owner(IGraphicDevice device, IUiDispatcher dispatcher) : IGraphicsDeviceOwner
    {
        private bool _disposed;

        public IGraphicDevice Device => device;

        public async ValueTask DisposeAsync()
        {
            if (_disposed)
            {
                return;
            }

            if (dispatcher.CheckAccess())
            {
                ((IDisposable)device).Dispose();
            }
            else
            {
                await dispatcher.InvokeAsync(() => ((IDisposable)device).Dispose());
            }

            _disposed = true;
        }
    }
}

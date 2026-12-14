using Lumyte.Graphics.Abstractions;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.KHR;

namespace Lumyte.Graphics.Vulkan;

/// <summary>Creates surfaces for windows owned by desktop UI hosts.</summary>
public sealed unsafe partial class VulkanDevice
{
    /// <summary>Creates a presentation surface for an existing Win32 window using VK_KHR_win32_surface.</summary>
    /// <param name="hInstance">The window class's module handle.</param>
    /// <param name="hwnd">A window that outlives the surface.</param>
    /// <returns>A caller-owned surface.</returns>
    public IGraphicsSurface CreateWin32Surface(nint hInstance, nint hwnd)
    {
        ArgumentOutOfRangeException.ThrowIfZero(hInstance);
        ArgumentOutOfRangeException.ThrowIfZero(hwnd);
        return CreateSurface(instance =>
        {
            if (!_api.TryGetInstanceExtension(instance, out KhrWin32Surface win32))
            {
                throw new NotSupportedException("VK_KHR_win32_surface is unavailable.");
            }

            using (win32)
            {
                var info = new Win32SurfaceCreateInfoKHR
                {
                    SType = StructureType.Win32SurfaceCreateInfoKhr,
                    Hinstance = hInstance,
                    Hwnd = hwnd,
                };
                Check(win32.CreateWin32Surface(instance, &info, null, out SurfaceKHR surface), "CreateWin32Surface");
                return surface;
            }
        });
    }

    /// <summary>Creates a presentation surface for an existing X11 window using VK_KHR_xlib_surface.</summary>
    /// <param name="display">An Xlib display connection that outlives the surface.</param>
    /// <param name="window">An X11 window that outlives the surface.</param>
    /// <returns>A caller-owned surface.</returns>
    public IGraphicsSurface CreateXlibSurface(nint display, nuint window)
    {
        ArgumentOutOfRangeException.ThrowIfZero(display);
        ArgumentOutOfRangeException.ThrowIfZero(window);
        return CreateSurface(instance =>
        {
            if (!_api.TryGetInstanceExtension(instance, out KhrXlibSurface xlib))
            {
                throw new NotSupportedException("VK_KHR_xlib_surface is unavailable.");
            }

            using (xlib)
            {
                var info = new XlibSurfaceCreateInfoKHR
                {
                    SType = StructureType.XlibSurfaceCreateInfoKhr,
                    Dpy = (nint*)display,
                    Window = unchecked((nint)window),
                };
                Check(xlib.CreateXlibSurface(instance, &info, null, out SurfaceKHR surface), "CreateXlibSurface");
                return surface;
            }
        });
    }
}

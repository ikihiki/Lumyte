using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Exercises actual X11 acquire, clear, submit, present and retirement with paired diagnostics.</summary>
public sealed partial class ValidatedPresentationNativeTests
{
    /// <summary>Checks the native Vulkan presentation ownership and synchronization chain.</summary>
    /// <param name="enabled">Whether optional managed diagnostics are enabled.</param>
    /// <returns>The native frame completion.</returns>
    [Trait("Execution", "Gpu")]
    [PresentationTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task VulkanClearAndPresentAsync(bool enabled)
    {
        using var window = new X11Window();
        using var raw = VulkanDevice.Create(new VulkanDeviceDesc
        {
            EnablePresentation = true,
            InstanceExtensions = ["VK_KHR_xlib_surface"],
        });
        using ValidationDevice? layer = enabled ? new(raw) : null;
        IGraphicDevice device = layer ?? (IGraphicDevice)raw;

        Assert.Equal(enabled, device.ValidationEnabled);
        Assert.True(raw.Caps.SupportsFrameOverlap);
        Assert.True(raw.Caps.SupportsOrderedPresentation);
        using IGraphicsSurface rawSurface = raw.CreateXlibSurface(window.Display, window.Window);
        using IGraphicsSurface? wrappedSurface = layer?.WrapSurface(rawSurface);
        await ClearAndPresentAsync(device, wrappedSurface ?? rawSurface);
    }

    /// <summary>Checks the native WebGPU presentation ownership and single-queue ordering chain.</summary>
    /// <param name="enabled">Whether optional managed diagnostics are enabled.</param>
    /// <returns>The native frame completion.</returns>
    [Trait("Execution", "Gpu")]
    [PresentationTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WgpuClearAndPresentAsync(bool enabled)
    {
        using var window = new X11Window();
        using var raw = WgpuDevice.Create();
        using ValidationDevice? layer = enabled ? new(raw) : null;
        IGraphicDevice device = layer ?? (IGraphicDevice)raw;

        Assert.Equal(enabled, device.ValidationEnabled);
        using IGraphicsSurface rawSurface = raw.CreateSurface(Ahjo.Wgpu.SurfaceSource.XlibWindow(window.Display, (ulong)window.Window));
        using IGraphicsSurface? wrappedSurface = layer?.WrapSurface(rawSurface);
        await ClearAndPresentAsync(device, wrappedSurface ?? rawSurface);
    }
}

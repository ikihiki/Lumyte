using Lumyte.Graphics.Validation;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks public drawing-to-effect-to-drawing with no native intermediate or view supplied by the caller.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks Vulkan logical drawing and opacity through six changed premultiplied frames.</summary>
    /// <returns>The completed native pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanDrawingFacadePixelsAsync()
    {
        using var raw = VulkanDevice.Create();
        using var device = new ValidationDevice(raw);
        await CheckDrawingFacadePixelsAsync(device);
    }

    /// <summary>Checks Wgpu logical drawing and opacity through six changed premultiplied frames.</summary>
    /// <returns>The completed native pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuDrawingFacadePixelsAsync()
    {
        using var raw = WgpuDevice.Create();
        using var device = new ValidationDevice(raw);
        await CheckDrawingFacadePixelsAsync(device);
    }
}

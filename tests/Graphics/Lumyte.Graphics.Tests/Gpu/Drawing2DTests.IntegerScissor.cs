using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Verifies the exact integer-scissor subset against winding and expected pixels.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Vulkan integer scissors preserve exact public-API pixels.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanIntegerScissorPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckIntegerScissorAsync(device);
    }

    /// <summary>Wgpu integer scissors preserve exact public-API pixels.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuIntegerScissorPixelsAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckIntegerScissorAsync(device);
    }
}

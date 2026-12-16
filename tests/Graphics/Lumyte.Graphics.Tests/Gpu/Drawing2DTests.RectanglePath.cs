using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Compares canonical rectangular paths to equivalent unspecialized winding contours.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks exact pixels for transformed fractional clips and both fill rules on Vulkan.</summary>
    /// <returns>The asynchronous pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanRectanglePathPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckRectanglePathsAsync(device);
    }

    /// <summary>Checks exact pixels for transformed fractional clips and both fill rules on wgpu.</summary>
    /// <returns>The asynchronous pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuRectanglePathPixelsAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckRectanglePathsAsync(device);
    }

    /// <summary>Non-invertible captured clips preserve transparent Vulkan pixels.</summary>
    /// <returns>The asynchronous pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanNonInvertibleRectangleClipPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckNonInvertibleRectangleClipAsync(device);
    }

    /// <summary>Non-invertible captured clips preserve transparent wgpu pixels.</summary>
    /// <returns>The asynchronous pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuNonInvertibleRectangleClipPixelsAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckNonInvertibleRectangleClipAsync(device);
    }
}

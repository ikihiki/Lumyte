using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks normalized mask fetches against independent sample-grid geometry.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Vulkan reads every packed mask lane and preserves correlated shape/paint samples.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanNormalizedClipSamplesAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckNormalizedClipSamplesAsync(device);
    }

    /// <summary>Wgpu reads every packed mask lane and preserves correlated shape/paint samples.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuNormalizedClipSamplesAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckNormalizedClipSamplesAsync(device);
    }

    /// <summary>Vulkan preserves transparency at each folded singular transform.</summary>
    /// <returns>The asynchronous GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanSingularFoldedClipPaintAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckSingularFoldedClipPaintAsync(device);
    }

    /// <summary>Wgpu preserves transparency at each folded singular transform.</summary>
    /// <returns>The asynchronous GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuSingularFoldedClipPaintAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckSingularFoldedClipPaintAsync(device);
    }
}

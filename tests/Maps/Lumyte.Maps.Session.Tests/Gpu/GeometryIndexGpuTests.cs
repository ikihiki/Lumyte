using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Pixel regressions for geometry spatial filtering on complex map-like paths.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Spatial filtering preserves holes, translucent union coverage, clipping and subpixel transforms.</summary>
    /// <returns>The completed real GPU readback comparison.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task IndexedGeometryPreservesComplexCoverageAsync()
    {
        using var device = VulkanDevice.Create();
        await VerifyIndexedGeometryAsync(device);
    }

    /// <summary>The native WebGPU path preserves sample coverage and painter order across instanced solid runs.</summary>
    /// <returns>The completed actual WebGPU readback comparison.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task IndexedGeometryPreservesWebGpuCoverageAsync()
    {
        using var device = WgpuDevice.Create();
        await VerifyIndexedGeometryAsync(device);
    }
}

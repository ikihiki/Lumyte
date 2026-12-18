using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Independent coverage checks for dynamic stroke evaluation.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Analytic round strokes match an independent sixteen-sample capsule-union oracle.</summary>
    /// <returns>The real GPU pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task DynamicStrokeMatchesCapsuleOracleAsync()
    {
        using var device = VulkanDevice.Create();
        await VerifyDynamicStrokeAsync(device);
        await VerifyAngularStrokeAsync(device);
    }

    /// <summary>The same analytic stroke and disjoint-cell route works on native WebGPU.</summary>
    /// <returns>The real GPU pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task DynamicStrokeMatchesWebGpuCapsuleOracleAsync()
    {
        using var device = WgpuDevice.Create();
        await VerifyDynamicStrokeAsync(device);
        await VerifyAngularStrokeAsync(device);
    }
}

using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks finite float-image values outside factory-color bounds through unit-opacity lowering.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks HDR, negative and small half-float image values with analytic expectations on wgpu.</summary>
    /// <returns>The asynchronous pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuUnitOpacityFloatImageAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckUnitOpacityFloatImageAsync(device);
    }

    /// <summary>Checks HDR, negative and small half-float image values with analytic expectations on Vulkan.</summary>
    /// <returns>The asynchronous pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanUnitOpacityFloatImageAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckUnitOpacityFloatImageAsync(device);
    }
}

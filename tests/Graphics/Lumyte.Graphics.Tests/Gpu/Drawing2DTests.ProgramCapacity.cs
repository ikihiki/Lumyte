using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks scratch capacities against independent pixel expectations.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks the small/large boundary and maximum program size on wgpu.</summary>
    /// <returns>The asynchronous pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuProgramCapacitiesAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckProgramCapacitiesAsync(device);
    }

    /// <summary>Checks the small/large boundary and maximum program size on Vulkan.</summary>
    /// <returns>The asynchronous pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanProgramCapacitiesAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckProgramCapacitiesAsync(device);
    }
}

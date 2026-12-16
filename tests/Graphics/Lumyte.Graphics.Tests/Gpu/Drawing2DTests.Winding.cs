using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks signed winding and parity with GPU readback.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks winding on Vulkan.</summary>
    /// <returns>The asynchronous GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanWindingAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckWindingAsync(device);
    }

    /// <summary>Checks winding on wgpu.</summary>
    /// <returns>The asynchronous GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuWindingAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckWindingAsync(device);
    }
}

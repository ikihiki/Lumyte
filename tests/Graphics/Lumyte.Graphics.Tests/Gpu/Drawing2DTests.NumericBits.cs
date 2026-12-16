using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks actual float4 storage loads preserve opaque integer bits without arithmetic.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks zeros, subnormals, infinities and NaN-looking integer patterns on Vulkan.</summary>
    /// <returns>The completed GPU readback.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanNumericStreamBitsAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckNumericStreamBitsAsync(device);
    }

    /// <summary>Checks the identical float4 bitcasts through the WGSL helper.</summary>
    /// <returns>The completed GPU readback.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuNumericStreamBitsAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckNumericStreamBitsAsync(device);
    }
}

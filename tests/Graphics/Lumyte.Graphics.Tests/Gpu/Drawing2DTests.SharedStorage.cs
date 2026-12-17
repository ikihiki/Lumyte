using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks generic batch allocation sharing without changing evaluator semantics.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks shared native-address ranges against separately allocated programs.</summary>
    /// <returns>The asynchronous readback checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanSharedStorageAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckSharedStorageAsync(device);
    }

    /// <summary>Checks the portable separate-allocation fallback.</summary>
    /// <returns>The asynchronous readback checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuSharedStorageFallbackAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckSharedStorageAsync(device);
    }
}

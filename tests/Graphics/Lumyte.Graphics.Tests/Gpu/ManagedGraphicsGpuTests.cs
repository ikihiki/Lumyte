using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks real GPU drawing and effect readback through resource-manager definitions and shared native programs.</summary>
public sealed partial class ManagedGraphicsGpuTests
{
    /// <summary>Checks Vulkan uses configured shared pipelines after renderer disposal and across effect graphs.</summary>
    /// <returns>The GPU check.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [IntegrationGpuFact]
    public async Task VulkanDefinedResourcesReadbackAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckAsync(device);
    }

    /// <summary>Checks wgpu uses configured shared pipelines after renderer disposal and across effect graphs.</summary>
    /// <returns>The GPU check.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [IntegrationGpuFact]
    public async Task WgpuDefinedResourcesReadbackAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckAsync(device);
    }
}

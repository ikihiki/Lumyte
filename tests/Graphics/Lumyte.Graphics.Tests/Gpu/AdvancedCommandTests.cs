using Lumyte.Graphics.Samples;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks portable indexed, indirect and depth/stencil commands.</summary>
public sealed partial class AdvancedCommandTests
{
    /// <summary>Checks wgpu pixels and GPU-generated indirect dispatch.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuAdvancedCommandsAsync()
    {
        using var device = WgpuDevice.Create();
        Assert.Contains("Advanced command checks passed", await AdvancedCommandExercise.RunAsync(device));
    }

    /// <summary>Checks Vulkan pixels and GPU-generated indirect dispatch.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanAdvancedCommandsAsync()
    {
        using var device = VulkanDevice.Create();
        Assert.Contains("Advanced command checks passed", await AdvancedCommandExercise.RunAsync(device));
    }

    /// <summary>Checks the new attachment variants with Vulkan pipeline caching disabled.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanUncachedAdvancedCommandsAsync()
    {
        using var device = VulkanDevice.Create(cacheGraphicsPipelines: false);
        Assert.Contains("Advanced command checks passed", await AdvancedCommandExercise.RunAsync(device));
    }
}

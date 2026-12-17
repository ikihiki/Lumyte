using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Samples;
using Lumyte.Graphics.Vulkan;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks portable indexed, indirect and depth/stencil commands.</summary>
public sealed partial class AdvancedCommandTests
{
    /// <summary>Checks the selected backend's pixels and GPU-generated indirect dispatch.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractAdvancedCommandsAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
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

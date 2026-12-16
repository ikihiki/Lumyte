using Lumyte.Graphics.Samples;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Verifies raw element layouts and common buffer behavior on actual devices.</summary>
public sealed partial class BufferTests
{
    /// <summary>Checks wgpu allocation, mapping, CPU copies and lifetime through common interfaces.</summary>
    /// <returns>A task that completes when common buffer checks finish.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuBuffersUseExplicitCpuAccessAsync()
    {
        using var device = WgpuDevice.Create();
        Assert.Contains("Buffer checks passed", await BufferExercise.RunAsync(device));
    }

    /// <summary>Checks Vulkan allocation, mapping, CPU copies and lifetime through common interfaces.</summary>
    /// <returns>A task that completes when common buffer checks finish.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanBuffersUseExplicitCpuAccessAsync()
    {
        using var device = VulkanDevice.Create();
        Assert.Contains("Buffer checks passed", await BufferExercise.RunAsync(device));
    }
}

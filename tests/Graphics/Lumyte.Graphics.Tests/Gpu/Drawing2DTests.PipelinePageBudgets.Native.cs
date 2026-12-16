using Lumyte.Graphics.Validation;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks page-local registrations and ordered pixels using real native backends.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks strict page budgets on real Vulkan, including layers and custom components.</summary>
    /// <returns>The completed native pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanTypedPipelinePageBudgetsAsync()
    {
        using var raw = VulkanDevice.Create();
        using var native = new ValidationDevice(raw);
        await CheckTypedPipelinePageBudgetsAsync(native);
    }

    /// <summary>Checks strict page budgets on real Wgpu, including layers and custom components.</summary>
    /// <returns>The completed native pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuTypedPipelinePageBudgetsAsync()
    {
        using var raw = WgpuDevice.Create();
        using var native = new ValidationDevice(raw);
        await CheckTypedPipelinePageBudgetsAsync(native);
    }
}

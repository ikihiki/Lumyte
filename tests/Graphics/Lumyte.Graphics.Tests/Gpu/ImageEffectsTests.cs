using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks shared image effects independently of the 2D drawing and layer implementations.</summary>
public sealed partial class ImageEffectsTests
{
    /// <summary>Checks matrix algebra, finite composite gaps, and two-axis convolution on Vulkan.</summary>
    /// <returns>The asynchronous GPU readback checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanImageEffectReadbackAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckMatrixAsync(device);
        await CheckCompositeGapAsync(device);
        await CheckLargeOriginOffsetAsync(device);
        await CheckTwoAxisBlurAsync(device);
        await CheckCustomEffectsAsync(device);
        await CheckDirectEffectsAsync(device);
    }

    /// <summary>Checks matrix algebra, finite composite gaps, and two-axis convolution on wgpu.</summary>
    /// <returns>The asynchronous GPU readback checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuImageEffectReadbackAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckMatrixAsync(device);
        await CheckCompositeGapAsync(device);
        await CheckLargeOriginOffsetAsync(device);
        await CheckTwoAxisBlurAsync(device);
        await CheckCustomEffectsAsync(device);
        await CheckDirectEffectsAsync(device);
    }

    /// <summary>Reuses one analyzed effect pipeline across Vulkan frames with analytic pixel checks.</summary>
    /// <returns>The GPU verification task.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanImageEffectPipelineReuseAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckPipelineReuseAsync(device);
    }

    /// <summary>Reuses one analyzed effect pipeline across wgpu frames with analytic pixel checks.</summary>
    /// <returns>The GPU verification task.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuImageEffectPipelineReuseAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckPipelineReuseAsync(device);
    }
}

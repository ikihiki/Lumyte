using Lumyte.Graphics.Validation;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Verifies current-frame data through the public renderer/session API on native backends.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks repeated native Vulkan recording, submission, completion and analytic pixel readback.</summary>
    /// <returns>The completed pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanRendererPipelineSessionRebindsFramesAsync()
    {
        using var raw = VulkanDevice.Create();
        using var device = new ValidationDevice(raw);
        await CheckRendererPipelineSessionFramesAsync(device);
    }

    /// <summary>Checks repeated native Wgpu recording, submission, completion and analytic pixel readback.</summary>
    /// <returns>The completed pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuRendererPipelineSessionRebindsFramesAsync()
    {
        using var raw = WgpuDevice.Create();
        using var device = new ValidationDevice(raw);
        await CheckRendererPipelineSessionFramesAsync(device);
    }

    /// <summary>Checks a shared retained graph writes A's texture before B samples it, including changed input.</summary>
    /// <returns>The completed pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanDistinctRendererTextureCompositionAsync()
    {
        using var raw = VulkanDevice.Create();
        using var device = new ValidationDevice(raw);
        await CheckRendererPipelineSessionFramesAsync(device, true);
    }

    /// <summary>Checks texture-mediated distinct renderer composition through Wgpu validation.</summary>
    /// <returns>The completed pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuDistinctRendererTextureCompositionAsync()
    {
        using var raw = WgpuDevice.Create();
        using var device = new ValidationDevice(raw);
        await CheckRendererPipelineSessionFramesAsync(device, true);
    }
}

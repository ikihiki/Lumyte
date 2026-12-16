using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks detached builtin lowering through ordinary graphics-template invocation.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Runs the independent geometry, correlated clips, paints, image and glyph oracles through template lowering.</summary>
    /// <returns>The software-Vulkan GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanPipelineTemplatesBuiltinFamiliesAsync()
    {
        IGraphicDevice device = _pixelDevices.Vulkan.Device;
        using IDisposable pixelScope = _pixelDevices.Vulkan.Enter();
        await CheckPipelineTemplateFamiliesAsync(device);
    }

    /// <summary>Runs the same independent oracles through WGSL template lowering.</summary>
    /// <returns>The wgpu GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuPipelineTemplatesBuiltinFamiliesAsync()
    {
        IGraphicDevice device = _pixelDevices.Wgpu.Device;
        using IDisposable pixelScope = _pixelDevices.Wgpu.Enter();
        await CheckPipelineTemplateFamiliesAsync(device);
    }

    /// <summary>Checks reusable drawing templates with fresh target, sampled input and native owner on Vulkan.</summary>
    /// <returns>The completed analytic readbacks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanDrawingPipelineTemplatesAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckDrawingPipelineTemplatesAsync(device);
    }

    /// <summary>Checks the same template and painter ordering with WGSL single-instance fallback draws.</summary>
    /// <returns>The completed analytic readbacks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuDrawingPipelineTemplatesAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckDrawingPipelineTemplatesAsync(device);
    }

    /// <summary>Checks declared layer opacity, deferred parent clipping and backdrop replacement through Vulkan templates.</summary>
    /// <returns>The completed layer readbacks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanLayerPipelineTemplatesAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckLayerPipelineTemplatesAsync(device);
    }

    /// <summary>Checks identical layer and backdrop declarations through wgpu templates.</summary>
    /// <returns>The completed layer readbacks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuLayerPipelineTemplatesAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckLayerPipelineTemplatesAsync(device);
    }
}

using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks the complete 2D pipeline against independently specified GPU pixel results.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks geometry, winding, transformed clips and coverage on Vulkan.</summary>
    /// <returns>The asynchronous GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanGeometryAndCoverageAsync()
    {
        IGraphicDevice device = _pixelDevices.Vulkan.Device;
        using IDisposable pixelScope = _pixelDevices.Vulkan.Enter();
        await CheckGeometryAsync(device);
        await CheckClipsAsync(device);
    }

    /// <summary>Checks geometry, winding, transformed clips and coverage on wgpu.</summary>
    /// <returns>The asynchronous GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuGeometryAndCoverageAsync()
    {
        IGraphicDevice device = _pixelDevices.Wgpu.Device;
        using IDisposable pixelScope = _pixelDevices.Wgpu.Enter();
        await CheckGeometryAsync(device);
        await CheckClipsAsync(device);
    }

    /// <summary>Checks linear-light paints and all COLRv1 composite modes on Vulkan.</summary>
    /// <returns>The asynchronous GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanPaintAndCompositeAsync()
    {
        IGraphicDevice device = _pixelDevices.Vulkan.Device;
        using IDisposable pixelScope = _pixelDevices.Vulkan.Enter();
        await CheckGradientsAsync(device);
        await CheckCompositesAsync(device);
        await CheckPaintOpacityAsync(device);
    }

    /// <summary>Checks linear-light paints and all COLRv1 composite modes on wgpu.</summary>
    /// <returns>The asynchronous GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuPaintAndCompositeAsync()
    {
        IGraphicDevice device = _pixelDevices.Wgpu.Device;
        using IDisposable pixelScope = _pixelDevices.Wgpu.Enter();
        await CheckGradientsAsync(device);
        await CheckCompositesAsync(device);
        await CheckPaintOpacityAsync(device);
    }

    /// <summary>Checks images, atlas sampling and external glyph representations on Vulkan.</summary>
    /// <returns>The asynchronous GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanImagesAndGlyphRepresentationsAsync()
    {
        IGraphicDevice device = _pixelDevices.Vulkan.Device;
        using IDisposable pixelScope = _pixelDevices.Vulkan.Enter();
        await CheckImagesAsync(device);
        await CheckGlyphRepresentationsAsync(device);
    }

    /// <summary>Checks images, atlas sampling and external glyph representations on wgpu.</summary>
    /// <returns>The asynchronous GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuImagesAndGlyphRepresentationsAsync()
    {
        IGraphicDevice device = _pixelDevices.Wgpu.Device;
        using IDisposable pixelScope = _pixelDevices.Wgpu.Enter();
        await CheckImagesAsync(device);
        await CheckGlyphRepresentationsAsync(device);
    }

    /// <summary>Checks layer effects, clip timing and backdrop replacement on Vulkan.</summary>
    /// <returns>The asynchronous GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanLayersEffectsAndBackdropAsync()
    {
        using var device = VulkanDevice.Create();
        using var reuse = new SerialDrawingResources(device);
        await CheckLayersAsync(device);
        await CheckEffectsAsync(device);
        await CheckBackdropAsync(device);
        await CheckComposedEffectsAsync(device);
        _fixedRecordEffects.Value = true;
        try
        {
            await CheckLayersAsync(device);
            await CheckEffectsAsync(device);
            await CheckBackdropAsync(device);
            await CheckComposedEffectsAsync(device);
        }
        finally
        {
            _fixedRecordEffects.Value = false;
        }
    }

    /// <summary>Checks layer effects, clip timing and backdrop replacement on wgpu.</summary>
    /// <returns>The asynchronous GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuLayersEffectsAndBackdropAsync()
    {
        using var device = WgpuDevice.Create();
        using var reuse = new SerialDrawingResources(device);
        await CheckLayersAsync(device);
        await CheckEffectsAsync(device);
        await CheckBackdropAsync(device);
        await CheckComposedEffectsAsync(device);
        _fixedRecordEffects.Value = true;
        try
        {
            await CheckLayersAsync(device);
            await CheckEffectsAsync(device);
            await CheckBackdropAsync(device);
            await CheckComposedEffectsAsync(device);
        }
        finally
        {
            _fixedRecordEffects.Value = false;
        }
    }

    /// <summary>Checks standalone preparation and sRGB encoding on Vulkan.</summary>
    /// <returns>The asynchronous GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanStandaloneSrgbTargetAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckStandaloneAsync(device);
    }

    /// <summary>Checks standalone preparation and sRGB encoding on wgpu.</summary>
    /// <returns>The asynchronous GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuStandaloneSrgbTargetAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckStandaloneAsync(device);
    }
}

using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks the complete 2D pipeline against independently specified GPU pixel results.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks geometry, winding, transformed clips and coverage on every contract backend.</summary>
    /// <returns>The asynchronous GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractGeometryAndCoverageAsync()
    {
        IGraphicDevice device = _pixelDevices.Backend.Device;
        using IDisposable pixelScope = _pixelDevices.Backend.Enter();
        await CheckGeometryAsync(device);
        await CheckClipsAsync(device);
    }

    /// <summary>Checks linear-light paints and all COLRv1 composite modes on every contract backend.</summary>
    /// <returns>The asynchronous GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractPaintAndCompositeAsync()
    {
        IGraphicDevice device = _pixelDevices.Backend.Device;
        using IDisposable pixelScope = _pixelDevices.Backend.Enter();
        await CheckGradientsAsync(device);
        await CheckCompositesAsync(device);
        await CheckPaintOpacityAsync(device);
    }

    /// <summary>Checks images, atlas sampling and external glyph representations on every contract backend.</summary>
    /// <returns>The asynchronous GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractImagesAndGlyphRepresentationsAsync()
    {
        IGraphicDevice device = _pixelDevices.Backend.Device;
        using IDisposable pixelScope = _pixelDevices.Backend.Enter();
        await CheckImagesAsync(device);
        await CheckGlyphRepresentationsAsync(device);
    }

    /// <summary>Checks layer effects, clip timing and backdrop replacement on every contract backend.</summary>
    /// <returns>The asynchronous GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractLayersEffectsAndBackdropAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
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

    /// <summary>Checks standalone preparation and sRGB encoding on every contract backend.</summary>
    /// <returns>The asynchronous GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractStandaloneSrgbTargetAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        await CheckStandaloneAsync(device);
    }
}

using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks shared image effects independently of the 2D drawing and layer implementations.</summary>
public sealed partial class ImageEffectsTests
{
    /// <summary>Checks matrix algebra, finite composite gaps, and two-axis convolution on every contract backend.</summary>
    /// <returns>The asynchronous GPU readback checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractImageEffectReadbackAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        await CheckMatrixAsync(device);
        await CheckCompositeGapAsync(device);
        await CheckLargeOriginOffsetAsync(device);
        await CheckTwoAxisBlurAsync(device);
        await CheckCustomEffectsAsync(device);
        await CheckDirectEffectsAsync(device);
    }

    /// <summary>Reuses one analyzed effect pipeline across wgpu frames with analytic pixel checks.</summary>
    /// <returns>The GPU verification task.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractImageEffectPipelineReuseAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        await CheckPipelineReuseAsync(device);
    }
}

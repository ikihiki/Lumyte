using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks normalized mask fetches against independent sample-grid geometry.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Wgpu reads every packed mask lane and preserves correlated shape/paint samples.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractNormalizedClipSamplesAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        await CheckNormalizedClipSamplesAsync(device);
    }

    /// <summary>Wgpu preserves transparency at each folded singular transform.</summary>
    /// <returns>The asynchronous GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractSingularFoldedClipPaintAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        await CheckSingularFoldedClipPaintAsync(device);
    }
}

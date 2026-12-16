using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Compares canonical rectangular paths to equivalent unspecialized winding contours.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks exact pixels for transformed fractional clips and both fill rules on every contract backend.</summary>
    /// <returns>The asynchronous pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractRectanglePathPixelsAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        await CheckRectanglePathsAsync(device);
    }

    /// <summary>Non-invertible captured clips preserve transparent wgpu pixels.</summary>
    /// <returns>The asynchronous pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractNonInvertibleRectangleClipPixelsAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        await CheckNonInvertibleRectangleClipAsync(device);
    }
}

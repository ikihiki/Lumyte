using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Verifies the exact integer-scissor subset against winding and expected pixels.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Wgpu integer scissors preserve exact public-API pixels.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractIntegerScissorPixelsAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        await CheckIntegerScissorAsync(device);
    }
}

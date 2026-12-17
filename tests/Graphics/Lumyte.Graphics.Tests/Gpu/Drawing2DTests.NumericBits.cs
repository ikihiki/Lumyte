using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks actual float4 storage loads preserve opaque integer bits without arithmetic.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks the identical float4 bitcasts through the WGSL helper.</summary>
    /// <returns>The completed GPU readback.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractNumericStreamBitsAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        await CheckNumericStreamBitsAsync(device);
    }
}

using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks finite float-image values outside factory-color bounds through unit-opacity lowering.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks HDR, negative and small half-float image values with analytic expectations on every contract backend.</summary>
    /// <returns>The asynchronous pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractUnitOpacityFloatImageAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        await CheckUnitOpacityFloatImageAsync(device);
    }
}

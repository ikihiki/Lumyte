using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks scratch capacities against independent pixel expectations.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks the small/large boundary and maximum program size on every contract backend.</summary>
    /// <returns>The asynchronous pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractProgramCapacitiesAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        await CheckProgramCapacitiesAsync(device);
    }
}

using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks real GPU drawing and effect readback through resource-manager definitions and shared native programs.</summary>
public sealed partial class ManagedGraphicsGpuTests
{
    /// <summary>Checks the selected backend's uses configured shared pipelines after renderer disposal and across effect graphs.</summary>
    /// <returns>The GPU check.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [IntegrationGpuFact]
    public async Task ContractDefinedResourcesReadbackAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        await CheckAsync(device);
    }
}

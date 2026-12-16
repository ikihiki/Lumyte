using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Samples;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks explicit binary GPU synchronization using the common API.</summary>
public sealed partial class SemaphoreTests
{
    /// <summary>Checks ordered wgpu semaphore submissions and explicit completion.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractExplicitSemaphoresAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        Assert.Contains("Semaphore checks passed", await SemaphoreExercise.RunAsync(device));
    }
}

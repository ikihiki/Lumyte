using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Samples;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Verifies raw element layouts and common buffer behavior on actual devices.</summary>
public sealed partial class BufferTests
{
    /// <summary>Checks the selected backend's allocation, mapping, CPU copies and lifetime through common interfaces.</summary>
    /// <returns>A task that completes when common buffer checks finish.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractBuffersUseExplicitCpuAccessAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        Assert.Contains("Buffer checks passed", await BufferExercise.RunAsync(device));
    }
}

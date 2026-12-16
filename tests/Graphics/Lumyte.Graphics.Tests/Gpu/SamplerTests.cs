using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Samples;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks sampler allocation and state using common APIs on actual devices.</summary>
public sealed partial class SamplerTests
{
    /// <summary>Checks the selected backend's filtering, addressing, LOD, anisotropy and ownership.</summary>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public void ContractSamplersPreserveRequestedState()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        Assert.Contains("Sampler checks passed", SamplerExercise.Run(device));
    }
}

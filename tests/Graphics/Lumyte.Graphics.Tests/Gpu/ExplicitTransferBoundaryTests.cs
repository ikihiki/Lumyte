using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Declarations are live ranges; only an explicit CPU transfer captures application values.</summary>
public sealed partial class ExplicitTransferBoundaryTests
{
    /// <summary>Wgpu observes mutations only at explicit CopyFrom boundaries, in both validation modes.</summary>
    /// <returns>The completed native readback checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractDeclarationsStayLiveUntilExplicitTransferAsync()
    {
        ShaderArtifact artifact = await ExplicitTransferExercise.CompileAsync(GpuContractDevice.ShaderTarget);
        foreach (bool validation in new[] { false, true })
        {
            using IDisposable rawOwner = GpuContractDevice.Create(out IGraphicDevice raw);
            using ValidationDevice? layer = validation ? new(raw) : null;
            IGraphicDevice device = layer ?? (IGraphicDevice)raw;

            await ExplicitTransferExercise.CheckAsync(device, artifact, validation);
        }
    }
}

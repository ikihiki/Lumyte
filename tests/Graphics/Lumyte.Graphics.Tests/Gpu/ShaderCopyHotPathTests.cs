using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Deterministic count, ownership, direct-span and callback lifetime regressions.</summary>
public sealed partial class ShaderCopyHotPathTests
{
    /// <summary>Real Wgpu transfers cover exact counts, failure invalidation and active-span callbacks.</summary>
    /// <returns>The native test completion.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractNativeCopyContractAsync()
    {
        ShaderArtifact artifact = await CompileAsync(GpuContractDevice.ShaderTarget);
        foreach (bool enabled in new[] { false, true })
        {
            using IDisposable rawOwner = GpuContractDevice.Create(out IGraphicDevice raw);
            using ValidationDevice? layer = enabled ? new(raw) : null;
            IGraphicDevice device = layer ?? (IGraphicDevice)raw;

            await CheckNativeAsync(device, artifact, enabled);
        }
    }
}

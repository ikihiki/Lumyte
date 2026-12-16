using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>One generated IShaderArguments struct works at both public transfer boundaries.</summary>
public sealed partial class UnifiedTransferInterfaceTests
{
    /// <summary>Wgpu consumes the same struct as a root and a GPU-loaded typed element.</summary>
    /// <returns>The completed readback checks in both validation modes.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractSameStructSupportsRootAndTypedBufferAsync()
    {
        (ShaderArtifact uniform, ShaderArtifact buffer) = await CompileAsync(GpuContractDevice.ShaderTarget);
        foreach (bool validation in new[] { false, true })
        {
            using IDisposable rawOwner = GpuContractDevice.Create(out IGraphicDevice raw);
            using ValidationDevice? layer = validation ? new(raw) : null;
            IGraphicDevice device = layer ?? (IGraphicDevice)raw;

            await CheckAsync(device, uniform, buffer);
            await CheckMiddleElementAsync(device, buffer, validation);
        }
    }
}

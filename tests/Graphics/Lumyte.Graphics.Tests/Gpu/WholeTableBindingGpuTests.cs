using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks native binding includes written textures not reachable through typed root references.</summary>
public sealed partial class WholeTableBindingGpuTests
{
    /// <summary>Wgpu projects sparse written slots without confusing capacity with registrations.</summary>
    /// <returns>The completed native readback checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractWholeTableNumericTextureIndexRendersGreenAsync()
    {
        foreach (bool validation in new[] { false, true })
        {
            using IDisposable rawOwner = GpuContractDevice.Create(out IGraphicDevice raw);
            using ValidationDevice? layer = validation ? new(raw) : null;
            IGraphicDevice device = layer ?? (IGraphicDevice)raw;

            await RenderAsync(device, GpuContractDevice.ShaderTarget, literal: false);
            await RenderAsync(device, GpuContractDevice.ShaderTarget, literal: true);
        }
    }
}

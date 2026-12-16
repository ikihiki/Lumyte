using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks typed callback arguments through actual native shader execution and readback.</summary>
public sealed partial class TypedGraphArgumentsTests
{
    /// <summary>Wgpu freezes ordinary typed values and validates the selected native pipeline at execution.</summary>
    /// <returns>The native submission and readback completion.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractTypedCallbackArgumentsAsync()
    {
        foreach (bool validation in new[] { false, true })
        {
            using IDisposable rawOwner = GpuContractDevice.Create(out IGraphicDevice raw);
            using ValidationDevice? layer = validation ? new(raw) : null;
            await CheckAsync(layer ?? (IGraphicDevice)raw);
        }
    }
}

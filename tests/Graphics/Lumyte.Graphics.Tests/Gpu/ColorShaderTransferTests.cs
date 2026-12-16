using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks merged color storage remains ordinary, unconverted C# wire data.</summary>
public sealed partial class ColorShaderTransferTests
{
    /// <summary>Both color encodings traverse valid native Wgpu copies with diagnostics disabled and enabled.</summary>
    /// <returns>The completed native copy checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractColorStorageCopiesRemainUnconvertedAsync()
    {
        foreach (bool validation in new[] { false, true })
        {
            using IDisposable rawOwner = GpuContractDevice.Create(out IGraphicDevice raw);
            using ValidationDevice? layer = validation ? new(raw) : null;
            IGraphicDevice device = layer ?? (IGraphicDevice)raw;

            await CopyColorsAsync(device);
        }
    }
}

using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Exercises ordinary nonpartial unmanaged values without a transfer interface.</summary>
public sealed partial class UnmanagedShaderTransferTests
{
    /// <summary>External numeric elements traverse explicit upload and readback on Wgpu.</summary>
    /// <returns>The completed transfer check.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractExternalNumericElementsTransferWithoutGeneratorAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        await TransferExternalElementsAsync(device);
    }

    /// <summary>Enabled managed diagnostics permit a valid Wgpu upload and readback.</summary>
    /// <returns>The completed transfer check.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractValidatedExternalElementsAsync()
    {
        using IDisposable rawOwner = GpuContractDevice.Create(out IGraphicDevice raw);
        using var device = new ValidationDevice(raw);
        await TransferExternalElementsAsync(device);
    }
}

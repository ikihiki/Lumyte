using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>One writable physical binding serves both logical shader helper classes.</summary>
public sealed partial class ReadWriteReservationGpuTests
{
    /// <summary>Runs the selected native backend path without creating overlapping storage aliases.</summary>
    /// <returns>The completed native readback checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractSameReservationReadAndWriteAsync()
    {
        using IDisposable rawOwner = GpuContractDevice.Create(out IGraphicDevice raw);
        await ExecuteAsync(raw, GpuContractDevice.ShaderTarget);
        using IDisposable validatedRawOwner = GpuContractDevice.Create(out IGraphicDevice validatedRaw);
        using var wrapped = new ValidationDevice(validatedRaw);
        await ExecuteAsync(wrapped, GpuContractDevice.ShaderTarget);
    }
}

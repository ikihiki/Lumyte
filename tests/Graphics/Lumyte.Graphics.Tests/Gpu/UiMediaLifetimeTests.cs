using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks borrowed media lifetime and actual pixels on explicitly enabled native backends.</summary>
public sealed partial class UiMediaLifetimeTests
{
    /// <summary>Runs media ownership, preparation and snapshot equivalence on every contract backend.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractBorrowedMediaSurvivesUntilGpuCompletionAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        await CheckAsync(device);
    }
}

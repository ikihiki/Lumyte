using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks UI clips, hosted surfaces and complete frame redraw using actual backend pixels.</summary>
public sealed partial class UiDrawingTests
{
    /// <summary>Checks direct UI rendering and successive fixed-content frames on every contract backend.</summary>
    /// <returns>The asynchronous pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [IntegrationGpuFact]
    public async Task ContractUiClippingAndRedrawAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        await CheckFramesAsync(device);
    }
}

using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Verifies current-frame data through the public renderer/session API on native backends.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks repeated native Wgpu recording, submission, completion and analytic pixel readback.</summary>
    /// <returns>The completed pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractRendererPipelineSessionRebindsFramesAsync()
    {
        using IDisposable rawOwner = GpuContractDevice.Create(out IGraphicDevice raw);
        using var device = new ValidationDevice(raw);
        await CheckRendererPipelineSessionFramesAsync(device);
    }

    /// <summary>Checks texture-mediated distinct renderer composition through Wgpu validation.</summary>
    /// <returns>The completed pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractDistinctRendererTextureCompositionAsync()
    {
        using IDisposable rawOwner = GpuContractDevice.Create(out IGraphicDevice raw);
        using var device = new ValidationDevice(raw);
        await CheckRendererPipelineSessionFramesAsync(device, true);
    }
}

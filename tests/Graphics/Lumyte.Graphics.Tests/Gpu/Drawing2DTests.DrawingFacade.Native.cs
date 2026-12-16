using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks public drawing-to-effect-to-drawing with no native intermediate or view supplied by the caller.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks Wgpu logical drawing and opacity through six changed premultiplied frames.</summary>
    /// <returns>The completed native pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractDrawingFacadePixelsAsync()
    {
        using IDisposable rawOwner = GpuContractDevice.Create(out IGraphicDevice raw);
        using var device = new ValidationDevice(raw);
        await CheckDrawingFacadePixelsAsync(device);
    }
}

using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Compares instanced rectangles with the original per-command evaluator.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks ordering, coverage, clip and fallback boundaries on every contract backend.</summary>
    /// <returns>The asynchronous pixel comparisons.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractRectangleBatchPixelsAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        await CheckRectangleBatchAsync(device);
    }
}

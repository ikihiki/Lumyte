using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks page-local registrations and ordered pixels using real native backends.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks strict page budgets on real Wgpu, including layers and custom components.</summary>
    /// <returns>The completed native pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractTypedPipelinePageBudgetsAsync()
    {
        using IDisposable rawOwner = GpuContractDevice.Create(out IGraphicDevice raw);
        using var native = new ValidationDevice(raw);
        await CheckTypedPipelinePageBudgetsAsync(native);
    }
}

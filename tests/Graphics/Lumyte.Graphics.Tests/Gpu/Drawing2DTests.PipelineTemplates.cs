using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks detached builtin lowering through ordinary graphics-template invocation.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Runs the same independent oracles through WGSL template lowering.</summary>
    /// <returns>The wgpu GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractPipelineTemplatesBuiltinFamiliesAsync()
    {
        IGraphicDevice device = _pixelDevices.Backend.Device;
        using IDisposable pixelScope = _pixelDevices.Backend.Enter();
        await CheckPipelineTemplateFamiliesAsync(device);
    }

    /// <summary>Checks the same template and painter ordering with WGSL single-instance fallback draws.</summary>
    /// <returns>The completed analytic readbacks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractDrawingPipelineTemplatesAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        await CheckDrawingPipelineTemplatesAsync(device);
    }

    /// <summary>Checks identical layer and backdrop declarations through wgpu templates.</summary>
    /// <returns>The completed layer readbacks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractLayerPipelineTemplatesAsync()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        await CheckLayerPipelineTemplatesAsync(device);
    }
}

using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks unmanaged resource helpers reach native root storage and produce shader-visible pixels.</summary>
public sealed partial class ShaderResourcesUnmanagedGpuTests
{
    /// <summary>Wgpu renders an ordinary unmanaged root with diagnostics disabled and enabled.</summary>
    /// <returns>The completed pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public async Task ContractUnmanagedHelperRendersNativeRootAsync()
    {
        foreach (bool validation in new[] { false, true })
        {
            using IDisposable rawOwner = GpuContractDevice.Create(out IGraphicDevice raw);
            using ValidationDevice? layer = validation ? new(raw) : null;
            IGraphicDevice device = layer ?? (IGraphicDevice)raw;

            await RenderAsync(device, GpuContractDevice.ShaderTarget);
        }
    }
}

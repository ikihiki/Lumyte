using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks merged color storage remains ordinary, unconverted C# wire data.</summary>
public sealed partial class ColorShaderTransferTests
{
    /// <summary>Both color encodings traverse valid native Vulkan copies with diagnostics disabled and enabled.</summary>
    /// <returns>The completed native copy checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanColorStorageCopiesRemainUnconvertedAsync()
    {
        foreach (bool validation in new[] { false, true })
        {
            using var raw = VulkanDevice.Create();
            using ValidationDevice? layer = validation ? new(raw) : null;
            IGraphicDevice device = layer ?? (IGraphicDevice)raw;

            await CopyColorsAsync(device);
        }
    }

    /// <summary>Both color encodings traverse valid native Wgpu copies with diagnostics disabled and enabled.</summary>
    /// <returns>The completed native copy checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuColorStorageCopiesRemainUnconvertedAsync()
    {
        foreach (bool validation in new[] { false, true })
        {
            using var raw = WgpuDevice.Create();
            using ValidationDevice? layer = validation ? new(raw) : null;
            IGraphicDevice device = layer ?? (IGraphicDevice)raw;

            await CopyColorsAsync(device);
        }
    }
}

using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks typed callback arguments through actual native shader execution and readback.</summary>
public sealed partial class TypedGraphArgumentsTests
{
    /// <summary>Vulkan freezes ordinary typed values and validates the selected native pipeline at execution.</summary>
    /// <returns>The native submission and readback completion.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanTypedCallbackArgumentsAsync()
    {
        foreach (bool validation in new[] { false, true })
        {
            using var raw = VulkanDevice.Create();
            using ValidationDevice? layer = validation ? new(raw) : null;
            await CheckAsync(layer ?? (IGraphicDevice)raw);
        }
    }

    /// <summary>Wgpu freezes ordinary typed values and validates the selected native pipeline at execution.</summary>
    /// <returns>The native submission and readback completion.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuTypedCallbackArgumentsAsync()
    {
        foreach (bool validation in new[] { false, true })
        {
            using var raw = WgpuDevice.Create();
            using ValidationDevice? layer = validation ? new(raw) : null;
            await CheckAsync(layer ?? (IGraphicDevice)raw);
        }
    }
}

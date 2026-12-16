using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks unmanaged resource helpers reach native root storage and produce shader-visible pixels.</summary>
public sealed partial class ShaderResourcesUnmanagedGpuTests
{
    /// <summary>Vulkan renders an ordinary unmanaged root with diagnostics disabled and enabled.</summary>
    /// <returns>The completed pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanUnmanagedHelperRendersNativeRootAsync()
    {
        foreach (bool validation in new[] { false, true })
        {
            using var raw = VulkanDevice.Create();
            using ValidationDevice? layer = validation ? new(raw) : null;
            IGraphicDevice device = layer ?? (IGraphicDevice)raw;

            await RenderAsync(device, ShaderTarget.SpirV);
        }
    }

    /// <summary>Wgpu renders an ordinary unmanaged root with diagnostics disabled and enabled.</summary>
    /// <returns>The completed pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuUnmanagedHelperRendersNativeRootAsync()
    {
        foreach (bool validation in new[] { false, true })
        {
            using var raw = WgpuDevice.Create();
            using ValidationDevice? layer = validation ? new(raw) : null;
            IGraphicDevice device = layer ?? (IGraphicDevice)raw;

            await RenderAsync(device, ShaderTarget.Wgsl);
        }
    }
}

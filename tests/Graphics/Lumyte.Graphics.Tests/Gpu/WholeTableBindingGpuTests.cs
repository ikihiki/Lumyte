using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks native binding includes written textures not reachable through typed root references.</summary>
public sealed partial class WholeTableBindingGpuTests
{
    /// <summary>Vulkan binds sparse written slots with validation both disabled and enabled.</summary>
    /// <returns>The completed native readback checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanWholeTableNumericTextureIndexRendersGreenAsync()
    {
        foreach (bool validation in new[] { false, true })
        {
            using var raw = VulkanDevice.Create();
            using ValidationDevice? layer = validation ? new(raw) : null;
            IGraphicDevice device = layer ?? (IGraphicDevice)raw;

            await RenderAsync(device, ShaderTarget.SpirV, literal: false);
            await RenderAsync(device, ShaderTarget.SpirV, literal: true);
        }
    }

    /// <summary>Wgpu projects sparse written slots without confusing capacity with registrations.</summary>
    /// <returns>The completed native readback checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuWholeTableNumericTextureIndexRendersGreenAsync()
    {
        foreach (bool validation in new[] { false, true })
        {
            using var raw = WgpuDevice.Create();
            using ValidationDevice? layer = validation ? new(raw) : null;
            IGraphicDevice device = layer ?? (IGraphicDevice)raw;

            await RenderAsync(device, ShaderTarget.Wgsl, literal: false);
            await RenderAsync(device, ShaderTarget.Wgsl, literal: true);
        }
    }
}

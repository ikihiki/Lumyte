using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Byte oracle for actual backend CopyFrom, without a shared encoder callback.</summary>
public sealed partial class NativeShaderWriterAbiTests
{
    /// <summary>WGSL stores stable slots, relative subranges, exact counts, and reserved zeros.</summary>
    /// <returns>The native checks with validation disabled and enabled.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuNativeBytesAsync()
    {
        ShaderArtifact artifact = await CompileAsync(ShaderTarget.Wgsl);
        foreach (bool validation in new[] { false, true })
        {
            using var raw = WgpuDevice.Create();
            using ValidationDevice? layer = validation ? new(raw) : null;
            IGraphicDevice device = layer ?? (IGraphicDevice)raw;

            await CheckAsync(device, artifact, ShaderTarget.Wgsl, validation);
        }
    }

    /// <summary>Vulkan stores actual native addresses plus subranges and exact counts.</summary>
    /// <returns>The native checks with validation disabled and enabled.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanNativeBytesAsync()
    {
        ShaderArtifact artifact = await CompileAsync(ShaderTarget.SpirV);
        foreach (bool validation in new[] { false, true })
        {
            using var raw = VulkanDevice.Create();
            using ValidationDevice? layer = validation ? new(raw) : null;
            IGraphicDevice device = layer ?? (IGraphicDevice)raw;

            await CheckAsync(device, artifact, ShaderTarget.SpirV, validation);
            await CheckAddressLifetimeAsync(raw);
        }
    }
}

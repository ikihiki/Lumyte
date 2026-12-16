using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>One generated IShaderArguments struct works at both public transfer boundaries.</summary>
public sealed partial class UnifiedTransferInterfaceTests
{
    /// <summary>Vulkan consumes the same struct as a root and a GPU-loaded typed element.</summary>
    /// <returns>The completed readback checks in both validation modes.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanSameStructSupportsRootAndTypedBufferAsync()
    {
        (ShaderArtifact uniform, ShaderArtifact buffer) = await CompileAsync(ShaderTarget.SpirV);
        foreach (bool validation in new[] { false, true })
        {
            using var raw = VulkanDevice.Create();
            using ValidationDevice? layer = validation ? new(raw) : null;
            IGraphicDevice device = layer ?? (IGraphicDevice)raw;

            await CheckAsync(device, uniform, buffer);
            await CheckMiddleElementAsync(device, buffer, validation);
        }
    }

    /// <summary>Wgpu consumes the same struct as a root and a GPU-loaded typed element.</summary>
    /// <returns>The completed readback checks in both validation modes.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuSameStructSupportsRootAndTypedBufferAsync()
    {
        (ShaderArtifact uniform, ShaderArtifact buffer) = await CompileAsync(ShaderTarget.Wgsl);
        foreach (bool validation in new[] { false, true })
        {
            using var raw = WgpuDevice.Create();
            using ValidationDevice? layer = validation ? new(raw) : null;
            IGraphicDevice device = layer ?? (IGraphicDevice)raw;

            await CheckAsync(device, uniform, buffer);
            await CheckMiddleElementAsync(device, buffer, validation);
        }
    }
}

using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Deterministic count, ownership, direct-span and callback lifetime regressions.</summary>
public sealed partial class ShaderCopyHotPathTests
{
    /// <summary>Real Wgpu transfers cover exact counts, failure invalidation and active-span callbacks.</summary>
    /// <returns>The native test completion.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuNativeCopyContractAsync()
    {
        ShaderArtifact artifact = await CompileAsync(ShaderTarget.Wgsl);
        foreach (bool enabled in new[] { false, true })
        {
            using var raw = WgpuDevice.Create();
            using ValidationDevice? layer = enabled ? new(raw) : null;
            IGraphicDevice device = layer ?? (IGraphicDevice)raw;

            await CheckNativeAsync(device, artifact, enabled);
        }
    }

    /// <summary>Real Vulkan transfers cover exact counts, failure invalidation and active-span callbacks.</summary>
    /// <returns>The native test completion.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanNativeCopyContractAsync()
    {
        ShaderArtifact artifact = await CompileAsync(ShaderTarget.SpirV);
        foreach (bool enabled in new[] { false, true })
        {
            using var raw = VulkanDevice.Create();
            using ValidationDevice? layer = enabled ? new(raw) : null;
            IGraphicDevice device = layer ?? (IGraphicDevice)raw;

            await CheckNativeAsync(device, artifact, enabled);
        }
    }
}

using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Declarations are live ranges; only an explicit CPU transfer captures application values.</summary>
public sealed partial class ExplicitTransferBoundaryTests
{
    /// <summary>Vulkan observes mutations only at explicit CopyFrom boundaries, in both validation modes.</summary>
    /// <returns>The completed native readback checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanDeclarationsStayLiveUntilExplicitTransferAsync()
    {
        ShaderArtifact artifact = await ExplicitTransferExercise.CompileAsync(ShaderTarget.SpirV);
        foreach (bool validation in new[] { false, true })
        {
            using var raw = VulkanDevice.Create();
            using ValidationDevice? layer = validation ? new(raw) : null;
            IGraphicDevice device = layer ?? (IGraphicDevice)raw;

            await ExplicitTransferExercise.CheckAsync(device, artifact, validation);
        }
    }

    /// <summary>Wgpu observes mutations only at explicit CopyFrom boundaries, in both validation modes.</summary>
    /// <returns>The completed native readback checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuDeclarationsStayLiveUntilExplicitTransferAsync()
    {
        ShaderArtifact artifact = await ExplicitTransferExercise.CompileAsync(ShaderTarget.Wgsl);
        foreach (bool validation in new[] { false, true })
        {
            using var raw = WgpuDevice.Create();
            using ValidationDevice? layer = validation ? new(raw) : null;
            IGraphicDevice device = layer ?? (IGraphicDevice)raw;

            await ExplicitTransferExercise.CheckAsync(device, artifact, validation);
        }
    }
}

using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>One writable physical binding serves both logical shader helper classes.</summary>
public sealed partial class ReadWriteReservationGpuTests
{
    /// <summary>Runs the native Vulkan path with and without the managed validation wrapper.</summary>
    /// <returns>The completed native readback checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanSameReservationReadAndWriteAsync()
    {
        using var raw = VulkanDevice.Create();
        await ExecuteAsync(raw, ShaderTarget.SpirV);
        using var validatedRaw = VulkanDevice.Create();
        using var wrapped = new ValidationDevice(validatedRaw);
        await ExecuteAsync(wrapped, ShaderTarget.SpirV);
    }

    /// <summary>Runs the native WebGPU path without creating overlapping storage aliases.</summary>
    /// <returns>The completed native readback checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuSameReservationReadAndWriteAsync()
    {
        using var raw = WgpuDevice.Create();
        await ExecuteAsync(raw, ShaderTarget.Wgsl);
        using var validatedRaw = WgpuDevice.Create();
        using var wrapped = new ValidationDevice(validatedRaw);
        await ExecuteAsync(wrapped, ShaderTarget.Wgsl);
    }
}

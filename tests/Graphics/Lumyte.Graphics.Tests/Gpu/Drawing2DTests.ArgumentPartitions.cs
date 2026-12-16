using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks whole-draw argument partitions with real native resources and submissions.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks strict admitted texture budgets in direct and graph drawing on Vulkan.</summary>
    /// <returns>The asynchronous GPU verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanArgumentPartitionsAsync()
    {
        using var raw = VulkanDevice.Create();
        using var device = new ValidationDevice(raw);
        await CheckNativeArgumentPartitionsAsync(device);
    }

    /// <summary>Checks strict admitted texture budgets in direct and graph drawing on wgpu.</summary>
    /// <returns>The asynchronous GPU verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuArgumentPartitionsAsync()
    {
        using var raw = WgpuDevice.Create();
        using var device = new ValidationDevice(raw);
        await CheckNativeArgumentPartitionsAsync(device);
    }

    /// <summary>Mis-sized WGSL storage ranges fail preflight before earlier valid reservations publish.</summary>
    /// <returns>The asynchronous GPU-device verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuArgumentRangeSizePreflightAsync()
    {
        using var native = WgpuDevice.Create();
        var device = new PartitionDevice(native, native.Caps.ArgumentTableBindingLimits.TextureSlots);
        using IGraphicsBuffer<byte> buffer = device.CreateBuffer<byte>(new() { Count = 4, Usage = BufferUsage.ShaderRead });
        using var plan = new ArgumentTablePlan(device);
        IGpuRef<byte>? earlier = null;
        plan.Reserve().RegisterBuffer(buffer.SliceElements(0, 4), reference => earlier = reference);
        plan.Reserve().RegisterBuffer(buffer.SliceElements(0, 1), _ => throw new InvalidOperationException("An invalid range must never publish."));
        Assert.Throws<NotSupportedException>(() => plan.Materialize());
        Assert.Empty(device.Tables);
        Assert.Null(earlier);
        await Task.CompletedTask;
    }
}

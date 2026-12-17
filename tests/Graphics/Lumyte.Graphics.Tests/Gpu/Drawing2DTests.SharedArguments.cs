using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Exercises shared-table retained ownership on actual backend submissions.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks depth one/three, reverse retirement and analytic mixed-pipeline pixels on Vulkan.</summary>
    /// <returns>The asynchronous GPU verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanSharedArgumentRetainedFramesAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckSharedArgumentFramesAsync(device, 1);
        await CheckSharedArgumentFramesAsync(device, 3);
        using var foreign = VulkanDevice.Create();
        using IGraphicsTexture texture = foreign.CreateTexture(new() { Width = 1, Height = 1, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.Sampled });
        using IGraphicsTextureView view = texture.CreateView();
        using var plan = new DrawingArgumentPlan2D(device);
        IGpuRef<IGraphicsTextureView>? reference = null;
        plan.RegisterTexture(view, resolved => reference = resolved);
        await Assert.ThrowsAsync<ArgumentException>(async () => await plan.SealAsync());
        Assert.Null(reference);
    }

    /// <summary>Checks the same retained ownership and output on the portable backend.</summary>
    /// <returns>The asynchronous GPU verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuSharedArgumentRetainedFramesAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckSharedArgumentFramesAsync(device, 1);
        await CheckSharedArgumentFramesAsync(device, 3);
    }
}

using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.Graphics.Virtualization.Tests;

/// <summary>Checks direct image publication and admission without simulating GPU pixels.</summary>
public sealed class DirectRasterizerTests
{
    /// <summary>Publishes only after submission and leaves the image independently caller-owned.</summary>
    /// <returns>The asynchronous ownership check.</returns>
    [Fact]
    public async Task CompletedImageOutlivesWorkerAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var scene = new DrawingScene2D();
        var worker = new DirectDrawingTileRasterizer2D(device);
        (IGraphicsTexture image, int regions) = await worker.RenderAsync(scene, 8, 12, TextureFormat.Rgba8Srgb, _ => Task.CompletedTask);
        Assert.Equal(1, regions);
        Assert.Equal(1, device.Counters.Submissions);
        await worker.DisposeAsync();
        Assert.Equal(1, device.Counters.LiveResources);
        using (IGraphicsTextureView view = image.CreateView())
        {
            Assert.Equal(8u, view.Texture.Width);
        }

        image.Dispose();
        Assert.Equal(0, device.Counters.LiveResources);
    }

    /// <summary>Owned rendering preserves its charge across cache ownership and validates admission before allocation.</summary>
    /// <returns>The asynchronous budget check.</returns>
    [Fact]
    public async Task OwnedRenderingHonorsImageReservationsAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var scene = new DrawingScene2D();
        await using var worker = new DirectDrawingTileRasterizer2D(device);
        var budget = new DrawingImageBudget2D(256);
        using DrawingImageReservation2D tooSmall = budget.TryReserve(128)!;
        await Assert.ThrowsAsync<ArgumentException>(() => worker.RenderOwnedAsync(scene, 8, 8, TextureFormat.Rgba8Srgb, tooSmall, _ => Task.CompletedTask));
        Assert.Equal(0, device.Counters.TextureCreates);
        Assert.Equal(0, budget.ChargedBytes);
        using DrawingImageReservation2D accepted = budget.TryReserve(256)!;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<(DrawingVirtualImage2D Image, int Regions)> pending = worker.RenderOwnedAsync(scene, 8, 8, TextureFormat.Rgba8Srgb, accepted, _ => gate.Task);
        Assert.False(pending.IsCompleted);
        accepted.Dispose();
        Assert.Equal(256, budget.ChargedBytes);
        gate.SetResult();
        (DrawingVirtualImage2D image, _) = await pending;
        await worker.DisposeAsync();
        Assert.Equal(256, budget.ChargedBytes);
        image.Dispose();
        Assert.Equal(0, budget.ChargedBytes);
        Assert.Equal(0, device.Counters.LiveResources);
    }

    /// <summary>Cancellation before submission returns all unpublished resources.</summary>
    /// <returns>The asynchronous cancellation check.</returns>
    [Fact]
    public async Task CancelledAdmissionDoesNotSubmitAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var scene = new DrawingScene2D();
        await using var worker = new DirectDrawingTileRasterizer2D(device);
        using var cancellation = new CancellationTokenSource();
        Task Admit(CancellationToken token)
        {
            cancellation.Cancel();
            return Task.CompletedTask;
        }

        await Assert.ThrowsAsync<OperationCanceledException>(() => worker.RenderAsync(scene, 8, 8, TextureFormat.Rgba8Srgb, Admit, cancellation.Token));
        Assert.Equal(0, device.Counters.Submissions);
        await worker.DisposeAsync();
        Assert.Equal(0, device.Counters.LiveResources);
    }

    /// <summary>Rejects overlap without disturbing the active frame or allowing premature disposal.</summary>
    /// <returns>The asynchronous serialization check.</returns>
    [Fact]
    public async Task ActiveAdmissionOwnsItsResourcesAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var scene = new DrawingScene2D();
        await using var worker = new DirectDrawingTileRasterizer2D(device);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<(IGraphicsTexture Image, int Regions)> active = worker.RenderAsync(scene, 8, 8, TextureFormat.Rgba8Srgb, _ => gate.Task);
        Assert.False(active.IsCompleted);
        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.RenderAsync(scene, 8, 8, TextureFormat.Rgba8Srgb, _ => Task.CompletedTask));
        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.DisposeAsync().AsTask());
        gate.SetResult();
        (IGraphicsTexture image, _) = await active;
        image.Dispose();
    }
}

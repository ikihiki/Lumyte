using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.Tests.Graphics;
using Xunit;

namespace Lumyte.Graphics.Virtualization.Tests;

/// <summary>Checks direct image publication and admission without simulating GPU pixels.</summary>
public sealed class DirectRasterizerTests
{
    /// <summary>Large solid strokes use a frame-local atlas, with fallback for soft edges and short runs.</summary>
    /// <param name="copies">Number of two-segment paths per run.</param>
    /// <param name="softness">Stroke edge softness.</param>
    /// <param name="expected">Expected patch batch count.</param>
    /// <returns>The retained selection and ownership check.</returns>
    [Theory]
    [InlineData(256, 0, 2)]
    [InlineData(255, 0, 0)]
    [InlineData(256, 1, 0)]
    public async Task RetainedStrokeSelectionAsync(int copies, float softness, int expected)
    {
        using var device = new Fake3D();
        using var scene = new DrawingScene2D();
        var path = new PathBuilder2D();
        path.MoveTo(new(1, 4));
        path.LineTo(new(15, 4));
        Path2D line = path.Build();
        var canvas = new Canvas2D();
        canvas.Begin();
        var style = new StrokeStyle2D { Width = 4, EdgeSoftness = softness };
        for (int run = 0; run < 2; run++)
        {
            canvas.FillRect(new(1, 1, 4, 4), SRgba<float>.Black);
            for (int i = 0; i < copies; i++)
            {
                canvas.StrokePath(line, SRgba<float>.Red, style);
            }
        }

        scene.Insert(scene.Root, 0, canvas.End());
        using (var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault()))
        using (IGraphicsTexture texture = device.CreateTexture(new() { Width = 16, Height = 16, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment }))
        using (IGraphicsTextureView view = texture.CreateView())
        using (DrawingSceneReadLease2D read = scene.Borrow())
        {
            using PreparedDrawingFrame2D frame = await renderer.PrepareAsync(read, new() { View = view, LoadOp = AttachmentLoadOp.Clear });
            Assert.Equal(expected, frame.StrokePatchBatchCount);
            Assert.Equal(expected == 0 ? 1 : 2, device.Counters.TextureCreates);

            using PreparedDrawingFrame2D second = await renderer.PrepareAsync(read, new() { View = view, LoadOp = AttachmentLoadOp.Clear });
            Assert.Equal(expected, second.StrokePatchBatchCount);
            Assert.Equal(expected == 0 ? 1 : 3, device.Counters.TextureCreates);
        }

        Assert.Equal(0, device.Counters.LiveResources);
    }

    /// <summary>Automatic selection dispatches compute only for eligible complex path runs.</summary>
    /// <param name="copies">Number of five-segment paths in the run.</param>
    /// <param name="antialias">Whether sample coverage is enabled.</param>
    /// <param name="width">Destination width in pixels.</param>
    /// <param name="expected">Whether the path run uses scanlines.</param>
    /// <returns>The direct tile recording and resource lifetime checks.</returns>
    [Theory]
    [InlineData(110, true, 32, true)]
    [InlineData(1, true, 32, false)]
    [InlineData(110, false, 32, false)]
    [InlineData(110, true, 2049, false)]
    public async Task DirectTileSelectsScanlineAsync(int copies, bool antialias, uint width, bool expected)
    {
        using var device = new Fake3D();
        using var scene = new DrawingScene2D();
        var path = new PathBuilder2D();
        path.MoveTo(new(2, 2));
        path.LineTo(new(16, 2));
        path.LineTo(new(16, 16));
        path.LineTo(new(2, 16));
        path.Close();
        Path2D square = path.Build();
        var tile = new Canvas2D();
        tile.Begin();
        tile.SetPathAntialias(antialias);
        tile.FillRect(new(0, 0, 32, 32), SRgba<float>.Black);
        for (int i = 0; i < copies; i++)
        {
            tile.FillPath(square, SRgba<float>.Red);
        }

        tile.FillRect(new(4, 4, 8, 8), SRgba<float>.Blue);
        scene.Insert(scene.Root, 0, tile.End());
        await using (var worker = new DirectDrawingTileRasterizer2D(device))
        {
            for (int i = 0; i < 2; i++)
            {
                long before = device.Counters.Dispatches;
                (IGraphicsTexture image, _) = await worker.RenderAsync(scene, width, 32, TextureFormat.Rgba8Srgb, _ => Task.CompletedTask);
                image.Dispose();
                Assert.Equal(expected, device.Counters.Dispatches > before);
            }
        }

        Assert.Equal(0, device.Counters.LiveResources);
    }

    /// <summary>Publishes only after submission and leaves the image independently caller-owned.</summary>
    /// <returns>The asynchronous ownership check.</returns>
    [Fact]
    public async Task CompletedImageOutlivesWorkerAsync()
    {
        using var device = new Fake3D();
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
        using var device = new Fake3D();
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
        using var device = new Fake3D();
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
        using var device = new Fake3D();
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

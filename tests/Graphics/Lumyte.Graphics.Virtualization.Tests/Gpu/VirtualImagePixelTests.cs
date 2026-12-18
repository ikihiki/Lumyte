using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Tests;
using Lumyte.Graphics.Wgpu;
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Xunit;

namespace Lumyte.Graphics.Virtualization.Tests;

/// <summary>Checks direct tile images and frame-pinned UI placement against independent direct pixels.</summary>
public sealed class VirtualImagePixelTests
{
    /// <summary>Cache eviction cannot invalidate a UI frame, and translation preserves direct rendering pixels.</summary>
    /// <returns>The software-capable device pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuFrameSurvivesEvictionAndMatchesDirectPixelsAsync()
    {
        using var device = WgpuDevice.Create();
        await using var rasterizer = new DirectDrawingTileRasterizer2D(device);
        using var scene = new DrawingScene2D();
        var tile = new Canvas2D();
        tile.Begin();
        tile.FillRect(new(0, 0, 8, 8), SRgba<float>.Red);
        tile.FillRect(new(2, 2, 3, 4), SRgba<float>.Blue);
        scene.Insert(scene.Root, 0, tile.End());
        using var cache = new DrawingVirtualSurface2D<string>(256);
        cache.Update([new("tile", 1, new(0, 0, 8, 8), new(0, 0, 8, 8))]);
        DrawingImageReservation2D reservation = cache.TryReserve(256)!;
        (DrawingVirtualImage2D image, _) = await rasterizer.RenderOwnedAsync(scene, 8, 8, TextureFormat.Rgba8Srgb, reservation, _ => Task.CompletedTask);
        Assert.True(cache.TryPublish("tile", 1, image));
        using var frame = new UiVirtualImageLayerFrame(cache.AcquireFrame(), Matrix3x2.CreateTranslation(4, 3));
        cache.Dispose();
        Assert.Equal(256, cache.ChargedBytes);
        DrawingImagePlacement2D placement = Assert.Single(frame.Images.ToArray());
        using (IGraphicsTextureView view = placement.Image.CreateView())
        using (IGraphicsSampler sampler = device.CreateSampler(new() { MinFilter = FilterMode.Nearest, MagFilter = FilterMode.Nearest, AddressU = AddressMode.ClampToEdge, AddressV = AddressMode.ClampToEdge }))
        {
            var actual = new Canvas2D();
            actual.Begin();
            actual.ClipRect(placement.Clip);
            actual.DrawImage(new(view, sampler, AlphaRepresentation2D.Premultiplied), new(0, 0, 8, 8), placement.Destination);
            byte[] pixels = await RenderAsync(device, actual.End());
            var expected = new Canvas2D();
            expected.Begin();
            expected.ClipRect(new(4, 3, 8, 8));
            expected.FillRect(new(4, 3, 8, 8), SRgba<float>.Red);
            expected.FillRect(new(6, 5, 3, 4), SRgba<float>.Blue);
            Assert.Equal(await RenderAsync(device, expected.End()), pixels);
            Assert.Equal(255, pixels[((3 * 16) + 4) * 4]);
            Assert.Equal(255, pixels[(((6 * 16) + 7) * 4) + 2]);
        }

        frame.Complete(default);
        Assert.Equal(0, cache.ChargedBytes);
    }

    /// <summary>Premultiplied transparent image composition preserves clipping and positive-axis scaling.</summary>
    /// <returns>The pixel comparison, allowing one intermediate eight-bit color rounding step.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuTransparentScaledImagesPreserveClipAsync()
    {
        using var device = WgpuDevice.Create();
        await using var rasterizer = new DirectDrawingTileRasterizer2D(device);
        using var scene = new DrawingScene2D();
        var tile = new Canvas2D();
        tile.Begin();
        tile.FillRect(new(1, 1, 6, 6), SRgba<float>.Red.WithAlpha(0.5f));
        tile.FillRect(new(3, 2, 3, 4), SRgba<float>.Blue.WithAlpha(0.5f));
        scene.Insert(scene.Root, 0, tile.End());
        using var cache = new DrawingVirtualSurface2D<string>(256);
        cache.Update([new("tile", 1, new(0, 0, 8, 8), new(2, 1, 4, 5))]);
        (DrawingVirtualImage2D image, _) = await rasterizer.RenderOwnedAsync(scene, 8, 8, TextureFormat.Rgba8Srgb, cache.TryReserve(256)!, _ => Task.CompletedTask);
        Assert.True(cache.TryPublish("tile", 1, image));
        using var frame = new UiVirtualImageLayerFrame(cache.AcquireFrame(), Matrix3x2.CreateScale(2));
        DrawingImagePlacement2D placement = Assert.Single(frame.Images.ToArray());
        using IGraphicsTextureView view = placement.Image.CreateView();
        using IGraphicsSampler sampler = device.CreateSampler(new() { MinFilter = FilterMode.Nearest, MagFilter = FilterMode.Nearest });
        var actual = new Canvas2D();
        actual.Begin();
        actual.ClipRect(placement.Clip);
        actual.DrawImage(new(view, sampler, AlphaRepresentation2D.Premultiplied), new(0, 0, 8, 8), placement.Destination);
        byte[] pixels = await RenderAsync(device, actual.End());
        var expected = new Canvas2D();
        expected.Begin();
        expected.ClipRect(new(4, 2, 8, 10));
        expected.FillRect(new(2, 2, 12, 12), SRgba<float>.Red.WithAlpha(0.5f));
        expected.FillRect(new(6, 4, 6, 8), SRgba<float>.Blue.WithAlpha(0.5f));
        byte[] direct = await RenderAsync(device, expected.End());
        for (int i = 0; i < pixels.Length; i++)
        {
            Assert.InRange(Math.Abs(pixels[i] - direct[i]), 0, 2);
        }
    }

    /// <summary>Mixed direct batches preserve painter order, fractional clipping, alpha and holes.</summary>
    /// <returns>The comparison of independently prepared path coverage methods.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task ScanlineMatchesAnalyticFillsAsync()
    {
        using var device = WgpuDevice.Create();
        var path = new PathBuilder2D();
        foreach (int inset in new[] { 1, 5 })
        {
            path.MoveTo(new(inset, inset));
            path.LineTo(new(16 - inset, inset));
            path.LineTo(new(16 - inset, 16 - inset));
            path.LineTo(new(inset, 16 - inset));
            path.Close();
        }

        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 16, 16), SRgba<float>.Blue);
        canvas.ClipRect(new(2.5f, 0, 12, 16));
        canvas.FillPath(path.Build(), SRgba<float>.Red.WithAlpha(0.5f), FillRule2D.EvenOdd);
        canvas.FillRect(new(3, 3, 2, 2), SRgba<float>.White);
        DrawList2D list = canvas.End();
        byte[] expected = await RenderAsync(device, list, DrawingPathFillMode2D.Analytic);
        byte[] pixels = await RenderAsync(device, list, DrawingPathFillMode2D.GpuScanline, expectedBatches: 1);
        Assert.Equal(expected, pixels);
        Assert.Equal(255, pixels[((3 * 16) + 3) * 4]);
        Assert.Equal(0, pixels[((7 * 16) + 7) * 4]);
        Assert.InRange(pixels[((7 * 16) + 4) * 4], 180, 195);
    }

    /// <summary>Rows exceeding the compact shader limit preserve even-odd parity.</summary>
    /// <returns>The automatic scanline pixel check.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task DenseScanlineRowsAsync()
    {
        using var device = WgpuDevice.Create();
        var path = new PathBuilder2D();
        for (int i = 0; i < 513; i++)
        {
            path.MoveTo(new(1, 1));
            path.LineTo(new(15, 1));
            path.LineTo(new(15, 15));
            path.LineTo(new(1, 15));
            path.Close();
        }

        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillPath(path.Build(), SRgba<float>.Red, FillRule2D.EvenOdd);
        byte[] pixels = await RenderAsync(device, canvas.End(), expectedBatches: 1);
        Assert.Equal(255, pixels[((7 * 16) + 7) * 4]);
        Assert.Equal(0, pixels[0]);
    }

    /// <summary>Separate stroke batches share a mask while preserving the clip, order and alpha.</summary>
    /// <returns>The Wgpu comparison against ordinary records.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task StrokePatchesPreserveOrderAsync()
    {
        using var device = WgpuDevice.Create();
        var path = new PathBuilder2D();
        path.MoveTo(new(0, 8));
        path.LineTo(new(16, 8));
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 16, 16), SRgba<float>.Blue);
        canvas.ClipRect(new(2.5f, 0, 12, 16));
        canvas.StrokePath(path.Build(), SRgba<float>.Red.WithAlpha(0.5f), new() { Width = 4 });
        canvas.FillRect(new(5, 6, 6, 4), SRgba<float>.White);
        path = new PathBuilder2D();
        path.MoveTo(new(8, 0));
        path.LineTo(new(8, 16));
        canvas.StrokePath(path.Build(), SRgba<float>.Black, new() { Width = 2 });
        DrawList2D list = canvas.End();
        byte[] expected = await RenderAsync(device, list, strokes: DrawingPathStrokeMode2D.Records);
        byte[] actual = await RenderAsync(device, list, strokes: DrawingPathStrokeMode2D.GpuPatches, expectedPatches: 2);
        Assert.InRange(actual[((8 * 16) + 4) * 4], 180, 195);
        Assert.Equal(255, actual[((8 * 16) + 6) * 4]);
        Assert.Equal(0, actual[((8 * 16) + 8) * 4]);
        Assert.Equal(0, actual[((8 * 16) + 1) * 4]);
        for (int i = 0; i < actual.Length; i++)
        {
            Assert.InRange(Math.Abs(actual[i] - expected[i]), 0, 2);
        }
    }

    private static async Task<byte[]> RenderAsync(IGraphicDevice device, DrawList2D content, DrawingPathFillMode2D mode = DrawingPathFillMode2D.Auto, int expectedBatches = 0, DrawingPathStrokeMode2D strokes = DrawingPathStrokeMode2D.Auto, int expectedPatches = 0)
    {
        using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault()) { PathFillMode = mode, PathStrokeMode = strokes };
        using IGraphicsTexture texture = device.CreateTexture(new() { Width = 16, Height = 16, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource });
        using IGraphicsTextureView view = texture.CreateView();
        using PreparedDraw2D drawing = await renderer.PrepareAsync(content, new() { View = view, LoadOp = AttachmentLoadOp.Clear, ClearColor = SRgba<float>.Black });
        Assert.Equal(expectedBatches, drawing.ScanlineBatchCount);
        Assert.Equal(expectedPatches, drawing.StrokePatchBatchCount);

        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = 16 * 256, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
        var copy = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
        commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = color });
        drawing.Record(commands);
        commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = color, After = copy });
        commands.CopyTextureToBuffer(new() { Texture = texture, Width = 16, Height = 16 }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = 256, RowsPerImage = 16 });
        commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        commands.Finish();
        using IGraphicsSubmission submitted = device.Queue.Submit([commands]);
        await submitted.WaitAsync();
        await readback.MapAsync();
        byte[] padded = new byte[16 * 256];
        readback.CopyTo(padded);
        readback.Unmap();
        byte[] result = new byte[16 * 16 * 4];
        for (int row = 0; row < 16; row++)
        {
            padded.AsSpan(row * 256, 64).CopyTo(result.AsSpan(row * 64, 64));
        }

        return result;
    }
}

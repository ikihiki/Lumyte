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

    private static async Task<byte[]> RenderAsync(IGraphicDevice device, DrawList2D content)
    {
        using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault());
        using IGraphicsTexture texture = device.CreateTexture(new() { Width = 16, Height = 16, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource });
        using IGraphicsTextureView view = texture.CreateView();
        using PreparedDraw2D drawing = await renderer.PrepareAsync(content, new() { View = view, LoadOp = AttachmentLoadOp.Clear, ClearColor = SRgba<float>.Black });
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

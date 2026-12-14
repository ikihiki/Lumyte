using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.Text;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks text-owned external MTSDF packets through the real shared 2D pipeline.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    /// <summary>Both geometry components preserve a prepared label between background and foreground paths.</summary>
    /// <returns>Pixel checks for both builder configurations.</returns>
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task PreparedContentKeepsMixedPainterOrderAsync()
    {
        using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        await using var text = new TextDrawingContext2D(device, new() { Quality = TextRenderingQuality2D.High, MaxCellSize = 64 });
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = new() { Width = 80, Height = 64, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        var path = new PathBuilder2D();
        path.MoveTo(new(0, 0));
        path.LineTo(new(24, 0));
        path.LineTo(new(24, 24));
        path.LineTo(new(0, 24));
        path.Close();
        Path2D square = path.Build();
        var shape = new GlyphShape2D(square);
        var unicode = new UnicodeSource(shape, shape);
        var run = new GlyphRun2D([new(shape, Matrix3x2.CreateTranslation(8, 8)) { Unicode = new(unicode, 0x41) }], PaintGraph2D.Solid(new(0, 1, 0, 1)));
        using var scene = new DrawingScene2D();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillPath(square, new SRgba<float>(0, 0, 1, 1));
        scene.Insert(scene.Root, 0, canvas.End());
        using (TextDrawingLease2D label = await text.AcquireDrawingAsync(run))
        {
            Assert.Contains(label.Content.Commands, command => command is FillRectCommand2D { Paint.Root: DistanceFieldPaintNode2D });
            scene.Insert(scene.Root, 1, label.Content);
        }

        canvas.Begin();
        canvas.Translate(new(16, 16));
        canvas.FillPath(square, new SRgba<float>(1, 0, 0, 1));
        scene.Insert(scene.Root, 2, canvas.End());
        byte[]? expected = null;
        foreach (DrawingPipelineComponent2D geometry in new[] { DrawingPipelineComponents2D.Standard, DrawingPipelineComponents2D.GpuScanline })
        {
            using IGraphicsTexture texture = device.CreateTexture(description);
            await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
            using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D().Use(geometry).UsePreparedContent().Build(session);
            byte[] pixels = await RenderAsync(device, session, renderer, resources, scene, texture, description);
            Assert.Equal(new byte[] { 0, 0, 255, 255 }, pixels.AsSpan(((4 * 80) + 4) * 4, 4).ToArray());
            Assert.Equal(new byte[] { 0, 255, 0, 255 }, pixels.AsSpan(((12 * 80) + 12) * 4, 4).ToArray());
            Assert.Equal(new byte[] { 255, 0, 0, 255 }, pixels.AsSpan(((20 * 80) + 20) * 4, 4).ToArray());
            expected ??= pixels;
            Assert.Equal(expected, pixels);
        }
    }

    /// <summary>Cold path, partial uploads, shared images, large paths and warm pan preserve visible content.</summary>
    /// <returns>The real-device cache and pixel assertions.</returns>
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task TextOwnedMtsdfPacketsPreserveWarmPanAsync()
    {
        using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        await using var text = new TextDrawingContext2D(device, new() { Quality = TextRenderingQuality2D.High, MaxCellSize = 64, MaxUploadBytesPerFrame = 4096 });
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = new() { Width = 80, Height = 64, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        using IGraphicsTexture actualTexture = device.CreateTexture(description);
        using IGraphicsTexture expectedTexture = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        await using var referenceSession = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.GpuScanline)
            .UsePreparedContent().Build(session);
        using DrawingRenderer2D reference = new DrawingPipelineBuilder2D().Build(referenceSession);
        using var scene = new DrawingScene2D();
        DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, new(4, 4, 60, 48));
        var path = new PathBuilder2D();
        path.MoveTo(new(0, 0));
        path.LineTo(new(24, 0));
        path.LineTo(new(24, 24));
        path.LineTo(new(0, 24));
        path.Close();
        path.MoveTo(new(8, 8));
        path.LineTo(new(8, 16));
        path.LineTo(new(16, 16));
        path.LineTo(new(16, 8));
        path.Close();
        var shape = new GlyphShape2D(path.Build());
        var secondPath = new PathBuilder2D();
        secondPath.MoveTo(new(0, 0));
        secondPath.LineTo(new(24, 0));
        secondPath.LineTo(new(24, 24));
        secondPath.LineTo(new(0, 24));
        secondPath.Close();
        var secondShape = new GlyphShape2D(secondPath.Build());
        var unicode = new UnicodeSource(shape, secondShape);
        var run = new GlyphRun2D([new(shape, Matrix3x2.Identity) { Unicode = new(unicode, 0x41) }, new(secondShape, Matrix3x2.CreateTranslation(32, 0)) { Unicode = new(unicode, 0x42) }, new(shape, Matrix3x2.CreateScale(3) * Matrix3x2.CreateTranslation(0, 30))], PaintGraph2D.Solid(new(0.2f, 0.8f, 0.1f, 1)));
        var style = new GlyphRunStyle2D { HaloWidth = 2, HaloColor = new(1, 0, 0, 0.5f) };
        DrawingNodeId2D label = viewport.Insert(0, text.GetDrawing(run, style: style), new(-2, -2, 76, 106));
        using var expectedScene = new DrawingScene2D();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.ClipRect(new(4, 4, 60, 48));
        canvas.Translate(new(4, 4));
        canvas.DrawGlyphRun(run, style);
        expectedScene.Insert(expectedScene.Root, 0, canvas.End());
        byte[] expected = await RenderAsync(device, referenceSession, reference, resources, expectedScene, expectedTexture, description);
        byte[] cold = await RenderAsync(device, session, renderer, resources, scene, actualTexture, description);
        for (int channel = 0; channel < cold.Length; channel++)
        {
            Assert.True(Math.Abs(cold[channel] - expected[channel]) <= 3, $"cold pixel {(channel / 4) % 80},{channel / 4 / 80}, channel {channel % 4}: actual={cold[channel]}, expected={expected[channel]}");
        }

        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        while (text.Statistics.ResidentGlyphs != 2)
        {
            await Task.Delay(1, deadline.Token);
            long previous = text.Statistics.UploadedBytes;
            await text.AdvanceAsync(deadline.Token);
            Assert.InRange(text.Statistics.UploadedBytes - previous, 0, 4096);
            viewport.ReplaceContent(label, text.GetDrawing(run, style: style), new(-2, -2, 76, 106));
            await RenderAsync(device, session, renderer, resources, scene, actualTexture, description);
        }

        for (int frame = 0; frame < 3; frame++)
        {
            await RenderAsync(device, session, renderer, resources, scene, actualTexture, description);
        }

        DrawList2D warm = text.GetDrawing(run, style: style);
        Assert.Same(warm, text.GetDrawing(run, style: style));
        byte[] pixels = await PixelsAsync(device, actualTexture);
        foreach ((int X, int Y) point in new[] { (8, 8), (16, 16), (40, 8), (48, 16) })
        {
            int pixel = ((point.Y * 80) + point.X) * 4;
            for (int channel = 0; channel < 4; channel++)
            {
                Assert.InRange(Math.Abs(pixels[pixel + channel] - expected[pixel + channel]), 0, 4);
            }
        }

        TextDrawingStatistics2D before = text.Statistics;
        viewport.SetCamera(new(-3, -2, 1));
        await RenderAsync(device, session, renderer, resources, scene, actualTexture, description);
        Assert.Equal(before.Generations, text.Statistics.Generations);
        Assert.Equal(before.UploadedBytes, text.Statistics.UploadedBytes);
        Assert.Equal(before.RunBuilds, text.Statistics.RunBuilds);
        Assert.Equal(1, before.Generations);
        Assert.Equal(1, before.Pages);

        var large = new GlyphRun2D([new(shape, Matrix3x2.CreateScale(100))], run.Paint);
        _ = text.GetDrawing(large);
        Assert.Equal(before.Generations, text.Statistics.Generations);
        Assert.Equal(0, text.Statistics.PendingBlocks);
        await text.DisposeAsync();
        await RenderAsync(device, session, renderer, resources, scene, actualTexture, description);
    }

    private sealed class UnicodeSource(GlyphShape2D first, GlyphShape2D second) : UnicodeGlyphSource2D
    {
        public override IReadOnlyList<GlyphShape2D?> LoadRange(int firstScalar, int count)
        {
            var result = new GlyphShape2D?[count];
            for (int index = 0; index < count; index++)
            {
                result[index] = (firstScalar + index) switch { 0x41 => first, 0x42 => second, _ => null };
            }

            return Array.AsReadOnly(result);
        }
    }
}

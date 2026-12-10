using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Wgpu;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Real-device comparisons for independent local preparation, current-coordinate sampling and tiled output.</summary>
public sealed class SpatialDrawingGpuTests
{
    /// <summary>Tiles preserve holes, self intersections, gradients, clips, alpha and view changes on both Windows backends.</summary>
    /// <returns>The reference pixel comparisons.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task TiledViewsMatchWholeTargetAsync()
    {
        foreach (bool direct in new[] { false, true })
        {
            if (direct && !OperatingSystem.IsWindows())
            {
                continue;
            }

            using IDisposable owner = direct ? Direct3D12Device.Create() : WgpuDevice.Create();
            var device = (IGraphicDevice)owner;
            DrawList2D content = Content(true);
            using var scene = new DrawingScene2D();
            scene.Insert(scene.Root, 0, content);
            DrawingNodeId2D second = scene.Insert(scene.Root, 1, content);
            scene.SetTransform(second, Matrix3x2.CreateTranslation(47.375f, 23.125f));
            using DrawingSnapshot2D snapshot = scene.CaptureSnapshot();
            using var baseline = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault());
            foreach (int edge in new[] { 32, 64, 128 })
            {
                using var tiled = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault()) { Tiling = new() { TileSizePixels = edge } };
                using DrawingPreparationTicket2D request = tiled.RequestPreparation(content, new());
                Assert.Equal((await RenderAsync(device, baseline, snapshot, new(), false)).Pixels, (await RenderAsync(device, tiled, snapshot, new(), false)).Pixels);
                foreach (Matrix3x2 view in new[] { Matrix3x2.Identity, Matrix3x2.CreateTranslation(3.125f, -1.375f), Matrix3x2.CreateScale(1.17f, .91f) * Matrix3x2.CreateRotation(.13f) })
                {
                    var options = new DrawingFrameOptions2D { ViewTransform = view };
                    Result expected = await RenderAsync(device, baseline, snapshot, options);
                    Result actual = await RenderAsync(device, tiled, snapshot, options);
                    Assert.Equal(expected.Pixels, actual.Pixels);
                    Assert.True(actual.Tiles.References > 0);
                    Assert.Equal(actual.Tiles.TotalTiles, actual.Tiles.CompleteTiles);
                    Assert.Equal(1, actual.Progress.ReadyGroups);
                    Assert.Equal(1, request.Progress.Builds);
                }
            }
        }
    }

    /// <summary>Upload chunks survive aborted commands, converge within a byte budget and draw no uninitialized content.</summary>
    /// <returns>The partial-upload and completion checks.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task ProgressiveUploadsConvergeAfterAbortAsync()
    {
        using IDisposable owner = OperatingSystem.IsWindows() ? Direct3D12Device.Create() : WgpuDevice.Create();
        var device = (IGraphicDevice)owner;
        using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault()) { Tiling = new() { TileSizePixels = 32 } };
        using var scene = new DrawingScene2D();
        var tiny = new Canvas2D();
        tiny.Begin();
        var line = new PathBuilder2D();
        line.MoveTo(new(10, 10));
        line.CubicTo(new(10, 100), new(130, -30), new(140, 100));
        tiny.StrokePath(line.Build(), new SRgba<float>(1, .5f, 0, .6f), new() { Width = 3, Join = LineJoin2D.Round });
        DrawList2D content = tiny.End();
        scene.Insert(scene.Root, 0, content);
        using DrawingSnapshot2D snapshot = scene.CaptureSnapshot();
        using DrawingPreparationTicket2D request = renderer.RequestPreparation(content, new());
        while (request.Progress.ReadyGroups == 0)
        {
            await renderer.AdvancePreparationAsync(1);
        }

        var options = new DrawingFrameOptions2D { Availability = DrawingFrameAvailability2D.Progressive, MaximumUploadBytes = 4096 };
        using (IGraphicsTexture texture = device.CreateTexture(Description()))
        using (IGraphicsTextureView view = texture.CreateView())
        using (PreparedDrawingFrame2D frame = await renderer.PrepareAsync(snapshot, new() { View = view, LoadOp = AttachmentLoadOp.Clear, PixelScale = 1.25f }, options))
        {
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            frame.Record(commands);
            commands.Dispose();
            frame.AbortUnsubmitted();
        }

        Result paused = await RenderAsync(device, renderer, snapshot, options with { MaximumUploadBytes = 0 });
        Assert.True(paused.Progress.PendingGroups > 0);
        Assert.True(paused.Tiles.IncompleteTiles > 0);
        Assert.All(paused.Pixels, value => Assert.Equal(0, value));
        int partial = 0;
        Result actual = paused;
        for (int index = 0; index < 1000 && actual.Progress.PendingGroups != 0; index++)
        {
            actual = await RenderAsync(device, renderer, snapshot, options);
            partial += actual.Progress.PendingGroups > 0 ? 1 : 0;
        }

        Assert.True(partial > 0);
        Assert.True(actual.Progress.PendingGroups == 0, $"Remaining copies: {actual.Progress.PendingUploadBytes}, retention: {renderer.RetentionStatistics}");
        using var baseline = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault());
        Assert.Equal((await RenderAsync(device, baseline, snapshot, new())).Pixels, actual.Pixels);
        Result resident = await RenderAsync(device, renderer, snapshot, options with { MaximumUploadBytes = 0 });
        Assert.Equal(actual.Pixels, resident.Pixels);
        Assert.Equal(0, resident.Progress.PendingGroups);
    }

    /// <summary>Offscreen preparation remains usable after a large move and shares confirmed immutable GPU payloads.</summary>
    /// <returns>The current-transform and reuse comparisons.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task MovingInstancesReuseLocalAndGpuPayloadsAsync()
    {
        using IDisposable owner = OperatingSystem.IsWindows() ? Direct3D12Device.Create() : WgpuDevice.Create();
        var device = (IGraphicDevice)owner;
        using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault()) { Tiling = new() { TileSizePixels = 64 } };
        using var baseline = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault());
        using var scene = new DrawingScene2D();
        DrawList2D content = Content(false);
        DrawingNodeId2D node = scene.Insert(scene.Root, 0, content);
        using DrawingPreparationTicket2D request = renderer.RequestPreparation(content, new());
        scene.SetTransform(node, Matrix3x2.CreateTranslation(-5000, -5000));
        using (DrawingSnapshot2D offscreen = scene.CaptureSnapshot())
        {
            await RenderAsync(device, renderer, offscreen, new());
        }

        scene.SetTransform(node, Matrix3x2.Identity);
        using DrawingSnapshot2D snapshot = scene.CaptureSnapshot();
        Result initial = await RenderAsync(device, renderer, snapshot, new());
        Assert.Equal((await RenderAsync(device, baseline, snapshot, new())).Pixels, initial.Pixels);
        long before = renderer.SharedNumericPayloadHits;
        var moved = new DrawingFrameOptions2D { ViewTransform = Matrix3x2.CreateTranslation(4.125f, 3.375f) };
        Result actual = await RenderAsync(device, renderer, snapshot, moved);
        Assert.Equal((await RenderAsync(device, baseline, snapshot, moved)).Pixels, actual.Pixels);
        Assert.True(renderer.SharedNumericPayloadHits > before);
        Assert.True(renderer.ReusedNumericUploadBytes > 0);
        Assert.Equal(1, request.Progress.Builds);
    }

    private static TextureDesc Description() => new() { Width = 193, Height = 145, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };

    private static DrawList2D Content(bool complex)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(-1000, -1000, 3000, 3000), new SRgba<float>(.15f, .2f, .3f, .2f));
        var enclosing = new PathBuilder2D();
        enclosing.MoveTo(new(-1000, -1000));
        enclosing.LineTo(new(2000, -900));
        enclosing.LineTo(new(3000, 2000));
        enclosing.LineTo(new(-800, 3000));
        enclosing.Close();
        canvas.FillPath(enclosing.Build(), new SRgba<float>(.1f, .3f, .2f, .15f), FillRule2D.NonZero);
        canvas.Save();
        if (complex)
        {
            var clip = new PathBuilder2D();
            clip.MoveTo(new(80, -30));
            clip.LineTo(new(220, 80));
            clip.LineTo(new(80, 190));
            clip.LineTo(new(-60, 80));
            clip.Close();
            canvas.ClipPath(clip.Build());
        }

        canvas.ConcatTransform(Matrix3x2.CreateScale(.45f));
        canvas.FillPath(FillExperimentScenes2D.Hole(false), new SRgba<float>(0, .5f, 1, .5f), FillRule2D.NonZero);
        canvas.StrokePath(FillExperimentScenes2D.Curves(), new SRgba<float>(1, .3f, .1f, .6f), new() { Width = 5, Join = LineJoin2D.Round });
        if (complex)
        {
            var paint = PaintGraph2D.LinearGradient(new(0, 0), new(300, 250), [new(0, new(1, 0, 0, .4f)), new(1, new(0, 1, 0, .7f))]);
            canvas.FillPath(FillExperimentScenes2D.Hole(true), paint, FillRule2D.EvenOdd);
            canvas.FillPath(FillExperimentScenes2D.Star(), new SRgba<float>(.6f, 1, .2f, .35f), FillRule2D.EvenOdd);
        }

        canvas.Restore();
        return canvas.End();
    }

    private static async Task<Result> RenderAsync(IGraphicDevice device, Renderer2D renderer, DrawingSnapshot2D source, DrawingFrameOptions2D options, bool useFrameOptions = true)
    {
        TextureDesc desc = Description();
        using IGraphicsTexture texture = device.CreateTexture(desc);
        using IGraphicsTextureView view = texture.CreateView();
        uint alignment = device.GetTextureCopyLayout(desc.Format).BytesPerRowAlignment;
        uint pitch = (((desc.Width * 4) + alignment - 1) / alignment) * alignment;
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = pitch * desc.Height, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        var target = new RenderTarget2D { View = view, LoadOp = AttachmentLoadOp.Clear, PixelScale = 1.25f };
        using PreparedDrawingFrame2D frame = useFrameOptions ? await renderer.PrepareAsync(source, target, options) : await renderer.PrepareAsync(source, target);
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite);
        var copy = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
        commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = color });
        frame.Record(commands);
        commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = color, After = copy });
        commands.CopyTextureToBuffer(new() { Texture = texture, Width = desc.Width, Height = desc.Height }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = desc.Height });
        commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        frame.AttachSubmission(submission);
        await submission.WaitAsync();
        commands.Dispose();
        frame.Retire();
        await readback.MapAsync();
        byte[] padded = new byte[readback.Count], pixels = new byte[desc.Width * desc.Height * 4];
        readback.CopyTo(padded);
        readback.Unmap();
        for (int y = 0; y < desc.Height; y++)
        {
            padded.AsSpan((int)(y * pitch), (int)desc.Width * 4).CopyTo(pixels.AsSpan(y * (int)desc.Width * 4));
        }

        return new(pixels, frame.PreparationProgress, frame.TileStatistics);
    }

    private sealed record Result(byte[] Pixels, DrawingPreparationProgress2D Progress, DrawingTileStatistics2D Tiles);
}

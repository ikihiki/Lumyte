using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Real-device comparisons for independent local preparation, current-coordinate sampling and tiled output.</summary>
public sealed partial class SpatialDrawingGpuTests
{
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

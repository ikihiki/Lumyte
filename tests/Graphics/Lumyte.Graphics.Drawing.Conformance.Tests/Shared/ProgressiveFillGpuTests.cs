using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks publication, moving-view fallback and shared transient GPU targets.</summary>
public sealed partial class ProgressiveFillGpuTests
{
    private static DrawingTargetInfo2D SmallTarget() => new() { Description = new() { Width = 160, Height = 128, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };

    private static DrawList2D CacheDrawing(object key, Vector2 offset, Path2D path, int count = 1)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.ClipRect(new(0, 0, 160, 128));
        canvas.SetPreparationGroup(key, Matrix3x2.CreateTranslation(offset));
        canvas.Translate(offset);
        for (int index = 0; index < count; index++)
        {
            canvas.FillPath(path, new SRgba<float>(0, 1, 0, .75f));
            canvas.StrokePath(path, new SRgba<float>(1, 1, 1, .5f), new() { Width = 2 });
        }

        return canvas.End();
    }

    private static async Task<ProgressiveFillFrame2D> ReadyAsync(ProgressiveFillRenderer2D renderer, DrawList2D drawing)
    {
        ProgressiveFillFrame2D frame = await renderer.RenderAsync(drawing, true);
        for (int attempt = 0; !frame.Complete && attempt < 1000; attempt++)
        {
            Assert.Null(frame.Error);
            frame = await renderer.RenderAsync(drawing, true);
        }

        Assert.True(frame.Complete, frame.Error);
        return frame;
    }
}

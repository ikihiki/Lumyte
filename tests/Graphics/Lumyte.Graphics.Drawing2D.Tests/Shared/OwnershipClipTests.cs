using Lumyte.Graphics.Abstractions;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks device-center ownership separately from ordinary antialiased clipping.</summary>
public sealed partial class OwnershipClipTests
{
    private static int Contains(ScissorRect bounds, int x) => x >= bounds.X && x < bounds.X + bounds.Width ? 1 : 0;

    private static NormalizedClip2D Normalize(DrawingCommand2D command, DrawingTargetInfo2D target) => NormalizedClip2D.Create(command.State.Clip.Elements, target);

    private static DrawingTargetInfo2D Target() => new() { Description = new() { Width = 32, Height = 32, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };

    private static DrawingCommand2D Record(Action<Canvas2D> action, bool fill = true)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        action(canvas);
        if (fill)
        {
            canvas.FillRect(new(0, 0, 32, 32), new SRgba<float>(1, 0, 0, 1));
        }

        return Assert.Single(canvas.End().Commands);
    }
}

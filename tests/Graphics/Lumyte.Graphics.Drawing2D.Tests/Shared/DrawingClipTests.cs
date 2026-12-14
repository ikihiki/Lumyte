using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks scissor results across command, clip and source-policy branches.</summary>
public sealed partial class DrawingClipTests
{
    private static void AssertScissor(DrawingCommand2D? command, DrawingState2D? state, Rect2D? source, bool hasOriginal, bool replace, ScissorRect? normalized, ScissorRect expected)
    {
        DrawingTargetInfo2D target = new() { PixelScale = 2, Description = new() { Width = 256, Height = 256, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };

        // Nonempty fixtures use unit pixels so their independent intersection is easy to audit.
        if (state is not null && state.Clip.Elements.Count != 0)
        {
            target = target with { PixelScale = 1 };
        }

        Assert.Equal(expected, DrawingBounds2D.GetScissor(command, state, target, source, hasOriginal, replace, normalized));
    }
}

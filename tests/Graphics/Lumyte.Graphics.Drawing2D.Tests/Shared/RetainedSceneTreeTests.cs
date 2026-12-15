using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks mutable ordered placement semantics and independent revisions.</summary>
public sealed partial class RetainedSceneTreeTests
{
    private static DrawList2D Content()
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 1, 1), new SRgba<float>(1, 0, 0, 1));
        return canvas.End();
    }
}

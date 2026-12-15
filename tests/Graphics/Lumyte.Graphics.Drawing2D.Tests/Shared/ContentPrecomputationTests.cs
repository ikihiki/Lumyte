using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks reference recording, precision validity and shared CPU ownership.</summary>
public sealed partial class ContentPrecomputationTests
{
    private static DrawList2D Drawing()
    {
        var path = new PathBuilder2D();
        path.MoveTo(new(1, 1));
        path.CubicTo(new(50, 1), new(1, 50), new(50, 50));
        path.LineTo(new(1, 50));
        path.Close();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillPath(path.Build(), new SRgba<float>(1, 0, 0, 0.5f));
        return canvas.End();
    }
}

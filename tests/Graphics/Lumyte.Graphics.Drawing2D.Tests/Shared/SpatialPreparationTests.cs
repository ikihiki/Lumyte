using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks viewport-free shared analysis, bounded requests and ordered screen ownership.</summary>
public sealed partial class SpatialPreparationTests
{
    private static DrawList2D Content()
    {
        var path = new PathBuilder2D();
        path.MoveTo(new(-4000, -3000));
        path.CubicTo(new(200, -500), new(6000, 1500), new(8000, 5000));
        path.LineTo(new(-4000, 5000));
        path.Close();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillPath(path.Build(), new SRgba<float>(1, 0, 0, .5f));
        return canvas.End();
    }
}

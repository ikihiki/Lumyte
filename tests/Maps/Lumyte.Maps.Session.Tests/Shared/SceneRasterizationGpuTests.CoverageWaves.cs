using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks shared generation without changing ordered composition or residency.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    private static DrawList2D WaveContent(float tint, bool simple)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        var hole = new PathBuilder2D();
        AppendCoverageBox(hole, 0.125f, 0.375f, 71.875f, 57.625f);
        AppendCoverageBox(hole, 16.125f, simple ? 0.375f : 16.375f, 48.875f, simple ? 57.625f : 40.625f);
        canvas.FillPath(hole.Build(), new SRgba<float>(0.8f, 0.2f + tint, 0.1f, 0.45f), FillRule2D.EvenOdd);
        if (simple)
        {
            // Validation tracks whole-buffer writes and attachment hazards;
            // isolate descriptor reuse from disjoint-row and ordered-ROP cases.
            return canvas.End();
        }

        var path = new PathBuilder2D();
        path.MoveTo(new(3.125f, 13.375f));
        path.LineTo(new(68.875f, 44.625f));
        canvas.StrokePath(path.Build(), new SRgba<float>(0.1f, 0.8f, 0.9f, 0.65f), new() { Width = 3.5f });
        var rectangle = new PathBuilder2D();
        AppendCoverageBox(rectangle, 24.125f, 4.375f, 60.875f, 48.625f);
        rectangle.MoveTo(new(40, 4.375f));
        rectangle.LineTo(new(40, 48.625f));
        rectangle.Close();
        canvas.FillPath(rectangle.Build(), new SRgba<float>(0.2f, 0.1f, 0.8f, 0.4f));
        return canvas.End();
    }
}

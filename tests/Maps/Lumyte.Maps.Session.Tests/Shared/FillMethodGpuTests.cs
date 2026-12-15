using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks experimental fill paths against independent per-sample winding.</summary>
public sealed partial class FillMethodGpuTests
{
    private static DrawList2D DenseRows(int rectangles, FillRule2D rule, bool overlap = false)
    {
        var path = new PathBuilder2D();
        for (int index = 0; index < rectangles; index++)
        {
            float x = overlap ? 12.125f : (rectangles == 2 ? 12.125f : rectangles == 130 ? 0.125f : -32.125f) + (index * 0.125f);
            path.MoveTo(new(x, 4.25f));
            path.LineTo(new(x + 0.09375f, 4.25f));
            path.LineTo(new(x + 0.09375f, 40.75f));
            path.LineTo(new(x, 40.75f));
            path.Close();
        }

        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.ClipRect(new(7.375f, 8.5f, 136.25f, 32));
        canvas.FillPath(path.Build(), new SRgba<float>(1, 1, 1, 1), rule);
        return canvas.End();
    }

    private static bool Inside(Vector4[] edges, double x, double y, FillRule2D rule)
    {
        int winding = 0;
        foreach (Vector4 edge in edges)
        {
            if (((edge.Y <= y && edge.W > y) || (edge.W <= y && edge.Y > y)) && edge.X + ((y - edge.Y) * (edge.Z - edge.X) / (edge.W - edge.Y)) > x)
            {
                winding += edge.W > edge.Y ? 1 : -1;
            }
        }

        return rule == FillRule2D.EvenOdd ? (winding & 1) != 0 : winding != 0;
    }

    private static double Linear(byte value)
    {
        double channel = value / 255.0;
        return channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
    }
}

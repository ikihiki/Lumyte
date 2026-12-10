using System.Numerics;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D;

internal static class FillExperimentScenes2D
{
    private static readonly Path2D _oppositeHole = Hole(false);
    private static readonly Path2D _sameHole = Hole(true);
    private static readonly Path2D _starPath = Star();
    private static readonly Path2D _curvePath = Curves();
    private static readonly Path2D _roadPath = CreateRoad();

    internal static DrawList2D Create(float width, float height, Vector2 offset, float zoom = 1, bool mixed = true, int copies = 1)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, width, height), new SRgba<float>(0.94f, 0.94f, 0.92f, 1));
        canvas.ClipRect(new(3.25f, 4.5f, width - 7, height - 9));
        canvas.Translate(offset);
        canvas.Scale(new(width / 400 * zoom, height / 300 * zoom));
        for (int copy = 0; copy < copies; copy++)
        {
            canvas.Save();
            canvas.Translate(new((copy % 4) * 7.13f, (copy / 4) * 6.37f));
            Path2D hole = _oppositeHole, same = _sameHole, star = _starPath, curve = _curvePath;
            canvas.FillPath(hole, new SRgba<float>(0.1f, 0.5f, 0.9f, 0.65f));
            canvas.Save();
            canvas.Translate(new(140, 0));
            canvas.FillPath(same, new SRgba<float>(0.2f, 0.7f, 0.4f, 0.6f), FillRule2D.EvenOdd);
            canvas.Restore();
            if (mixed)
            {
                Road(canvas);
            }

            canvas.Save();
            canvas.Translate(new(270, 15));
            canvas.FillPath(same, new SRgba<float>(0.7f, 0.3f, 0.8f, 0.55f), FillRule2D.NonZero);
            canvas.Restore();
            canvas.FillPath(star, new SRgba<float>(0.95f, 0.4f, 0.15f, 0.7f), FillRule2D.EvenOdd);
            canvas.Save();
            canvas.Translate(new(130, 5));
            canvas.FillPath(star, new SRgba<float>(0.6f, 0.2f, 0.8f, 0.55f), FillRule2D.NonZero);
            canvas.Restore();
            canvas.FillPath(curve, new SRgba<float>(0.1f, 0.65f, 0.75f, 0.6f), FillRule2D.EvenOdd);
            if (mixed)
            {
                Road(canvas);
            }

            canvas.Restore();
        }

        return canvas.End();
    }

    internal static Path2D Hole(bool sameOrientation)
    {
        var path = new PathBuilder2D();
        path.MoveTo(new(12, 12));
        path.LineTo(new(115, 12));
        path.LineTo(new(115, 110));
        path.LineTo(new(12, 110));
        path.Close();
        path.MoveTo(new(35, 35));
        path.LineTo(sameOrientation ? new(90, 35) : new(35, 85));
        path.LineTo(new(90, 85));
        path.LineTo(sameOrientation ? new(35, 85) : new(90, 35));
        path.Close();
        return path.Build();
    }

    internal static Path2D Star()
    {
        var path = new PathBuilder2D();
        for (int index = 0; index < 5; index++)
        {
            double angle = ((index * 4 * Math.PI) / 5) - (Math.PI / 2);
            Vector2 point = new(80 + (float)(65 * Math.Cos(angle)), 205 + (float)(65 * Math.Sin(angle)));
            if (index == 0)
            {
                path.MoveTo(point);
            }
            else
            {
                path.LineTo(point);
            }
        }

        path.Close();
        return path.Build();
    }

    internal static Path2D Curves()
    {
        var path = new PathBuilder2D();
        path.MoveTo(new(255, 140));
        path.CubicTo(new(420, 105), new(250, 325), new(365, 250));
        path.QuadraticTo(new(440, 110), new(255, 255));
        path.CubicTo(new(225, 200), new(390, 185), new(255, 140));
        path.Close();
        return path.Build();
    }

    private static Path2D CreateRoad()
    {
        var road = new PathBuilder2D();
        road.MoveTo(new(-30, 65));
        road.LineTo(new(150, 145));
        road.LineTo(new(420, 45));
        return road.Build(PathOptimizationHints2D.ReuseGeometry);
    }

    private static void Road(Canvas2D canvas) => canvas.StrokePath(_roadPath, new SRgba<float>(0.2f, 0.15f, 0.1f, 0.7f), new() { Width = 7, Join = LineJoin2D.Round, Cap = LineCap2D.Round });
}

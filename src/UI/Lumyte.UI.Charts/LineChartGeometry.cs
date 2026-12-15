using System.Numerics;

namespace Lumyte.UI.Charts;

/// <summary>Builds deterministic clipped geometry without fonts, GPU resources or per-point widgets.</summary>
public static class LineChartGeometry
{
    /// <summary>Creates line segments, preserving gaps and intersections with the visible bounds.</summary>
    /// <param name="series">The immutable observations.</param>
    /// <param name="viewport">The explicit plot bounds.</param>
    /// <returns>The immutable normalized segments.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Projection exceeds supported finite arithmetic.</exception>
    public static IReadOnlyList<ChartSegment> Build(ChartSeries series, ChartViewport viewport) => BuildCore(series, viewport, 0, 0, Vector2.One);

    internal static IReadOnlyList<ChartSegment> BuildForDrawing(ChartSeries series, ChartViewport viewport, Vector2 size, float stroke) =>
        size.X <= 0 || size.Y <= 0 ? Array.Empty<ChartSegment>() : BuildCore(series, viewport, (stroke / 2d) / size.X, (stroke / 2d) / size.Y, size);

    private static IReadOnlyList<ChartSegment> BuildCore(ChartSeries series, ChartViewport viewport, double paddingX, double paddingY, Vector2 size)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(viewport);
        var result = new List<ChartSegment>();
        for (int i = 1; i < series.Points.Count; i++)
        {
            ChartPoint a = series.Points[i - 1];
            ChartPoint b = series.Points[i];
            if (a.Y is not double av || b.Y is not double bv)
            {
                continue;
            }

            double x0 = (a.X - viewport.MinimumX) / (viewport.MaximumX - viewport.MinimumX);
            double x1 = (b.X - viewport.MinimumX) / (viewport.MaximumX - viewport.MinimumX);
            double y0 = (av - viewport.MinimumY) / (viewport.MaximumY - viewport.MinimumY);
            double y1 = (bv - viewport.MinimumY) / (viewport.MaximumY - viewport.MinimumY);
            double dx = x1 - x0;
            double dy = y1 - y0;
            if (!double.IsFinite(x0) || !double.IsFinite(x1) || !double.IsFinite(dx)
                || !double.IsFinite(y0) || !double.IsFinite(y1) || !double.IsFinite(dy))
            {
                throw new ArgumentOutOfRangeException(nameof(series), "Projection exceeds finite arithmetic.");
            }

            if (Math.Max(Math.Max(Math.Abs(x0), Math.Abs(x1)), Math.Max(Math.Abs(y0), Math.Abs(y1))) > 1_048_576)
            {
                if (ExactChartClipping.Build(a, b, viewport, paddingX, paddingY, size) is { } exact)
                {
                    result.Add(exact);
                }

                continue;
            }

            double lo = 0;
            double hi = 1;
            if (Clip(-dx, x0 + paddingX, ref lo, ref hi) && Clip(dx, (1 + paddingX) - x0, ref lo, ref hi)
                && Clip(-dy, y0 + paddingY, ref lo, ref hi) && Clip(dy, (1 + paddingY) - y0, ref lo, ref hi))
            {
                result.Add(new(Project(x0 + (lo * dx), y0 + (lo * dy), paddingX, paddingY, size), Project(x0 + (hi * dx), y0 + (hi * dy), paddingX, paddingY, size)));
            }
        }

        return result.AsReadOnly();
    }

    private static Vector2 Project(double x, double y, double paddingX, double paddingY, Vector2 size)
    {
        var result = new Vector2((float)(Math.Clamp(x, -paddingX, 1 + paddingX) * size.X), (float)((1 - Math.Clamp(y, -paddingY, 1 + paddingY)) * size.Y));
        if (!float.IsFinite(result.X) || !float.IsFinite(result.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(size), "Stroke projection exceeds finite drawing coordinates.");
        }

        return result;
    }

    private static bool Clip(double p, double q, ref double lo, ref double hi)
    {
        if (p == 0)
        {
            return q >= 0;
        }

        double t = q / p;
        if (p < 0)
        {
            lo = Math.Max(lo, t);
        }
        else
        {
            hi = Math.Min(hi, t);
        }

        return lo <= hi;
    }
}

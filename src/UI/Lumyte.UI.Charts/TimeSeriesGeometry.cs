using System.Numerics;

namespace Lumyte.UI.Charts;

/// <summary>Builds deterministic clipped geometry without fonts, GPU resources or per-point widgets.</summary>
public static class TimeSeriesGeometry
{
    /// <summary>Creates line segments, preserving gaps and intersections with the visible bounds.</summary>
    /// <param name="series">The immutable observations.</param>
    /// <param name="viewport">The explicit plot bounds.</param>
    /// <returns>The immutable normalized segments.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Projection exceeds supported finite arithmetic.</exception>
    public static IReadOnlyList<ChartSegment> Build(TimeSeries series, TimeSeriesViewport viewport)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(viewport);
        var result = new List<ChartSegment>();
        for (int i = 1; i < series.Points.Count; i++)
        {
            TimeSeriesPoint a = series.Points[i - 1];
            TimeSeriesPoint b = series.Points[i];
            if (a.Value is not double av || b.Value is not double bv || b.Time < viewport.Start || a.Time > viewport.End)
            {
                continue;
            }

            double x0 = (double)(a.Time.UtcTicks - viewport.Start.UtcTicks) / (viewport.End.UtcTicks - viewport.Start.UtcTicks);
            double x1 = (double)(b.Time.UtcTicks - viewport.Start.UtcTicks) / (viewport.End.UtcTicks - viewport.Start.UtcTicks);
            double y0 = (av - viewport.Minimum) / (viewport.Maximum - viewport.Minimum);
            double y1 = (bv - viewport.Minimum) / (viewport.Maximum - viewport.Minimum);
            double dx = x1 - x0;
            double dy = y1 - y0;
            if (!double.IsFinite(y0) || !double.IsFinite(y1) || !double.IsFinite(dy))
            {
                throw new ArgumentOutOfRangeException(nameof(series), "Projection exceeds finite arithmetic.");
            }

            double lo = 0;
            double hi = 1;
            if (Clip(-dx, x0, ref lo, ref hi) && Clip(dx, 1 - x0, ref lo, ref hi)
                && Clip(-dy, y0, ref lo, ref hi) && Clip(dy, 1 - y0, ref lo, ref hi))
            {
                result.Add(new(Project(x0 + (lo * dx), y0 + (lo * dy)), Project(x0 + (hi * dx), y0 + (hi * dy))));
            }
        }

        return result.AsReadOnly();
    }

    private static Vector2 Project(double x, double y) => new((float)Math.Clamp(x, 0, 1), (float)(1 - Math.Clamp(y, 0, 1)));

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

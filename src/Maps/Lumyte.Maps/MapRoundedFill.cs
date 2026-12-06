using System.Numerics;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps;

/// <summary>Local Mercator scale per corner, independent of camera latitude, translation and fallback ownership.</summary>
internal static class MapRoundedFill
{
    // Ground distance / cos(latitude); cos(latitude) = sech(Mercator ordinate).
    // Clamp buffered coordinates to the supported Web Mercator latitude interval.
    internal static double LogicalDistance(double meters, double world, double mercatorY) =>
        meters * world * Math.Cosh(Math.PI * (1 - (2 * Math.Clamp(mercatorY, 0, 1)))) / 40075016.68557849;

    internal static void Append(PathBuilder2D builder, MapTilePath path, uint extent, MapTileId tile, double left, double top, double world, double meters)
    {
        if (path.Points.Length > 65536)
        {
            throw new InvalidOperationException("Rounded contour exceeds 65536 input vertices.");
        }

        var points = new List<MapPoint>(path.Points.Length);
        foreach (MapPoint point in path.Points)
        {
            if (points.Count == 0 || points[^1] != point)
            {
                points.Add(point);
            }
        }

        if (points.Count > 1 && points[0] == points[^1])
        {
            points.RemoveAt(points.Count - 1);
        }

        // Preserve degenerate MVT contours as empty rather than manufacturing a fill.
        if (points.Count < 3)
        {
            return;
        }

        double count = 1 << tile.Zoom;
        double scale = world / count / extent;
        Vector2 Position(MapPoint point) => new((float)(left + (point.X * scale)), (float)(top + (point.Y * scale)));
        for (int i = 0; i < points.Count; i++)
        {
            MapPoint current = points[i];
            MapPoint previous = points[(i + points.Count - 1) % points.Count];
            MapPoint next = points[(i + 1) % points.Count];
            double ax = ((double)previous.X - current.X) * scale;
            double ay = ((double)previous.Y - current.Y) * scale;
            double bx = ((double)next.X - current.X) * scale;
            double by = ((double)next.Y - current.Y) * scale;
            double a = Math.Sqrt((ax * ax) + (ay * ay));
            double b = Math.Sqrt((bx * bx) + (by * by));
            double distance = LogicalDistance(meters, world, (tile.Y + ((double)current.Y / extent)) / count);
            double trim = Math.Min(distance, Math.Min(a, b) / 2);
            Vector2 center = Position(current);
            var before = new Vector2((float)(center.X + (ax * trim / a)), (float)(center.Y + (ay * trim / a)));
            var after = new Vector2((float)(center.X + (bx * trim / b)), (float)(center.Y + (by * trim / b)));
            if (i == 0)
            {
                builder.MoveTo(before);
            }
            else
            {
                builder.LineTo(before);
            }

            builder.QuadraticTo(center, after);
        }

        builder.Close();
    }
}

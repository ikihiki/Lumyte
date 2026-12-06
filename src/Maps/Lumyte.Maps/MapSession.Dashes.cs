using System.Numerics;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps;

/// <summary>Records logical-pixel dash fragments after the shared preflight reservation.</summary>
public sealed partial class MapSession
{
    private static void RecordLine(DrawingCanvas2D canvas, MapTileFeature feature, uint extent, Placement placement, MapStyleLayer paint, double zoom)
    {
        if (paint.HasLinePattern)
        {
            RecordLinePattern(canvas, feature, extent, placement, paint, zoom);
            return;
        }

        if (paint.LineGradient is not null)
        {
            RecordGradient(canvas, feature, extent, placement, paint, zoom);
            return;
        }

        float offset = paint.ResolveLineOffset(feature, zoom);
        float gap = paint.ResolveLineGapWidth(feature, zoom);
        float side = gap > 0 ? (gap + paint.Stroke!.Width) / 2 : 0;
        for (int pass = 0; pass < (gap > 0 ? 2 : 1); pass++)
        {
            float displacement = offset + (gap > 0 ? (pass == 0 ? -side : side) : 0);
            if (paint.Dash is not null)
            {
                RecordDashed(canvas, feature, extent, placement, paint, displacement);
            }
            else
            {
                canvas.StrokePath(BuildPath(feature, extent, placement.Left, placement, displacement), paint.Paint, paint.Stroke!);
            }
        }
    }

    private static void RecordDashed(DrawingCanvas2D canvas, MapTileFeature feature, uint extent, Placement placement, MapStyleLayer paint, float lineOffset)
    {
        MapDashStyle dash = paint.Dash!;
        foreach (MapTilePath path in feature.Paths)
        {
            int patternIndex = 0;
            double phase = ((dash.Offset % dash.Cycle) + dash.Cycle) % dash.Cycle;
            while (phase >= dash.Pattern[patternIndex])
            {
                phase -= dash.Pattern[patternIndex];
                patternIndex = (patternIndex + 1) % dash.Pattern.Count;
            }

            double remaining = dash.Pattern[patternIndex] - phase;
            PathBuilder2D? builder = null;
            int segments = feature.GeometryType == MapGeometryType.Polygon ? path.Points.Length : path.Points.Length - 1;
            for (int i = 0; i < segments; i++)
            {
                MapPoint a = path.Points[i];
                MapPoint b = path.Points[(i + 1) % path.Points.Length];
                double ax = placement.Left + (a.X * placement.Size / extent);
                double ay = placement.Top + (a.Y * placement.Size / extent);
                double dx = ((double)b.X - a.X) * placement.Size / extent;
                double dy = ((double)b.Y - a.Y) * placement.Size / extent;
                Vector2 offsetA = LateralOffset(path, i, feature.GeometryType == MapGeometryType.Polygon, lineOffset);
                Vector2 offsetB = LateralOffset(path, (i + 1) % path.Points.Length, feature.GeometryType == MapGeometryType.Polygon, lineOffset);
                ax += offsetA.X;
                ay += offsetA.Y;
                dx += (double)offsetB.X - offsetA.X;
                dy += (double)offsetB.Y - offsetA.Y;
                double length = Math.Sqrt((dx * dx) + (dy * dy));
                double cursor = 0;
                while (cursor < length)
                {
                    double take = Math.Min(remaining, length - cursor);
                    if (patternIndex % 2 == 0)
                    {
                        if (builder is null)
                        {
                            builder = new PathBuilder2D();
                            builder.MoveTo(new Vector2((float)(ax + (dx * cursor / length)), (float)(ay + (dy * cursor / length))));
                        }

                        builder.LineTo(new Vector2((float)(ax + (dx * (cursor + take) / length)), (float)(ay + (dy * (cursor + take) / length))));
                    }

                    cursor += take;
                    remaining -= take;
                    if (remaining <= 0)
                    {
                        if (builder is not null)
                        {
                            canvas.StrokePath(builder.Build(), paint.Paint, paint.Stroke!);
                            builder = null;
                        }

                        patternIndex = (patternIndex + 1) % dash.Pattern.Count;
                        remaining = dash.Pattern[patternIndex];
                    }
                }
            }

            if (builder is not null)
            {
                canvas.StrokePath(builder.Build(), paint.Paint, paint.Stroke!);
            }
        }
    }
}

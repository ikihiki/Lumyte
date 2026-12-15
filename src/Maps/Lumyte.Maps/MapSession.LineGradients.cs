using System.Numerics;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps;

/// <summary>Original-source gradient paths use the same preparation during atomic preflight and recording.</summary>
public sealed partial class MapSession
{
    private static void RecordGradient(DrawingCanvas2D? canvas, MapTileFeature feature, uint extent, Placement placement, MapStyleLayer paint, double zoom)
    {
        if (feature.GeometryType != MapGeometryType.LineString)
        {
            throw new InvalidOperationException("Source gradients require line geometry.");
        }

        float opacity = paint.ResolveLineGradientOpacity(feature, zoom);
        float offset = paint.ResolveLineOffset(feature, zoom);
        float gap = paint.ResolveLineGapWidth(feature, zoom);
        float side = gap > 0 ? (gap + paint.Stroke!.Width) / 2 : 0;
        for (int pass = 0; pass < (gap > 0 ? 2 : 1); pass++)
        {
            float displacement = offset + (gap > 0 ? (pass == 0 ? -side : side) : 0);
            foreach (MapTilePath path in feature.Paths)
            {
                if (path.IsHole || path.LineMetrics is not { } metrics || path.Points.Length != metrics.Progress.Count || path.Points.Length is < 2 or > 1025)
                {
                    throw new InvalidOperationException("Original source line metrics must match each geometry vertex.");
                }

                var points = new Vector2[path.Points.Length];
                var builder = new PathBuilder2D();
                for (int index = 0; index < points.Length; index++)
                {
                    MapPoint point = path.Points[index];
                    points[index] = new((float)(placement.Left + (point.X * placement.Size / extent)), (float)(placement.Top + (point.Y * placement.Size / extent)));
                    points[index] += LateralOffset(path, index, false, displacement);
                    if (index == 0)
                    {
                        builder.MoveTo(points[index]);
                    }
                    else
                    {
                        builder.LineTo(points[index]);
                    }
                }

                // Displacement changes geometry only, never the original source fraction range.
                PaintGraph2D color = paint.LineGradient!.CreatePaint(points, metrics, opacity);
                canvas?.StrokePath(builder.Build(), color, paint.Stroke!);
            }
        }
    }

    private void ValidateGradientRecords(DrawItem item, MapStyleLayer paint, Placement placement, int copies)
    {
        if (paint.LineGradient is null)
        {
            return;
        }

        Entry entry = item.Entry;
        (double cameraX, double cameraY) = Camera.Project();
        Vector2 translation = paint.ResolveTranslation(Camera.Zoom);
        double sourceCount = 1 << entry.Id.Zoom;
        for (int copy = 0; copy < copies; copy++)
        {
            double sourceX = entry.Id.X + ((placement.First + copy) * sourceCount);
            double left = (((sourceX / sourceCount) - cameraX) * placement.World) + (_viewport.X / 2.0) + translation.X;
            double top = (((entry.Id.Y / sourceCount) - cameraY) * placement.World) + (_viewport.Y / 2.0) + translation.Y;
            var source = new Placement(left, top, placement.World / sourceCount, placement.World, 0);
            foreach (MapTileLayer layer in entry.Lease!.Value.Layers)
            {
                if (layer.Name != paint.SourceLayer)
                {
                    continue;
                }

                foreach (MapTileFeature feature in layer.Features)
                {
                    if (Eligible(feature, paint) && paint.Resolve(feature, Camera.Zoom) is { } active && Eligible(feature, active))
                    {
                        RecordGradient(null, feature, layer.Extent, source, active, Camera.Zoom);
                    }
                }
            }
        }
    }
}

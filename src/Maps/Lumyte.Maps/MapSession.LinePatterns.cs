using System.Numerics;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps;

/// <summary>Prepared line images validate source placement and paint before any canvas writes.</summary>
public sealed partial class MapSession
{
    private static void RecordLinePattern(DrawingCanvas2D? canvas, MapTileFeature feature, uint extent, Placement placement, MapStyleLayer paint, double zoom)
    {
        if (feature.GeometryType is not (MapGeometryType.LineString or MapGeometryType.Polygon))
        {
            throw new InvalidOperationException("Line patterns require line/ring geometry.");
        }

        (MapPreparedSprite? sprite, float opacity, float floorWidth) = paint.ResolveLinePattern(feature, zoom);
        if (sprite is null)
        {
            return;
        }

        double period = sprite.Entry.Region.Width * (double)floorWidth / sprite.Entry.Region.Height;
        foreach (MapTilePath path in feature.Paths)
        {
            bool ring = feature.GeometryType == MapGeometryType.Polygon;
            if (path.Points.Length < (ring ? 3 : 2) || path.Points.Length > (ring ? 1024 : 1025) || (!ring && path.IsHole))
            {
                throw new InvalidOperationException("Line pattern path capacity or geometry contract failed.");
            }

            double phase = 0;
            if (path.LineMetrics is { } metrics)
            {
                if (ring || metrics.Progress.Count != path.Points.Length)
                {
                    throw new InvalidOperationException("Source pattern metrics must match an open line.");
                }

                phase = (metrics.TotalProjectedLength * placement.World * metrics.Progress[0]) % period;
            }

            var points = new Vector2[path.Points.Length + (ring ? 1 : 0)];
            var builder = new PathBuilder2D();
            for (int i = 0; i < points.Length; i++)
            {
                MapPoint point = path.Points[i % path.Points.Length];
                points[i] = new((float)(placement.Left + (point.X * placement.Size / extent)), (float)(placement.Top + (point.Y * placement.Size / extent)));
                if (i == 0)
                {
                    builder.MoveTo(points[i]);
                }
                else
                {
                    builder.LineTo(points[i]);
                }
            }

            if (ring)
            {
                builder.Close();
            }

            var image = PaintGraph2D.PolylineImagePattern(points, new()
            {
                View = sprite.Image.View,
                Source = sprite.Entry.Region,
                Alpha = sprite.Image.Alpha,
                Filter = sprite.Image.Sampler.Desc.MagFilter == Graphics.Abstractions.FilterMode.Nearest ? ImageFilter2D.Nearest : ImageFilter2D.Linear,
                TileX = ImageTileMode2D.Repeat,
                TileY = ImageTileMode2D.Clamp,
                PatternToLocal = Matrix3x2.CreateScale(floorWidth / sprite.Entry.Region.Height, paint.Stroke!.Width / sprite.Entry.Region.Height) * Matrix3x2.CreateTranslation(-(float)phase, -paint.Stroke.Width / 2),
            });
            canvas?.StrokePath(builder.Build(), opacity == 1 ? image : PaintGraph2D.Opacity(opacity, image), paint.Stroke!);
        }
    }

    private void ValidateLinePatternRecords(DrawItem item, MapStyleLayer paint, Placement placement, int copies)
    {
        if (!paint.HasLinePattern)
        {
            return;
        }

        if (_viewport.X > 1048576 || _viewport.Y > 1048576)
        {
            throw new InvalidOperationException("Line pattern logical viewport exceeds coordinate capacity.");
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
                        RecordLinePattern(null, feature, layer.Extent, source, active, Camera.Zoom);
                    }
                }
            }
        }
    }
}

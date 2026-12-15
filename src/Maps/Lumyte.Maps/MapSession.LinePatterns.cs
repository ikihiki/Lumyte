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

        float offset = paint.ResolveLineOffset(feature, zoom);
        float gap = paint.ResolveLineGapWidth(feature, zoom);
        float strokeWidth = paint.Stroke!.Width;
        float outerWidth = gap > 0 ? gap + (2 * strokeWidth) : strokeWidth;
        float side = gap > 0 ? (gap + strokeWidth) / 2 : 0;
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

            // Both gap bands sample one offset centerline image, never two independently stretched images.
            var points = new Vector2[path.Points.Length + (ring ? 1 : 0)];
            for (int i = 0; i < points.Length; i++)
            {
                int index = i % path.Points.Length;
                MapPoint point = path.Points[index];
                points[i] = new((float)(placement.Left + (point.X * placement.Size / extent)), (float)(placement.Top + (point.Y * placement.Size / extent)));
                points[i] += LateralOffset(path, index, ring, offset);
            }

            var image = PaintGraph2D.PolylineImagePattern(points, new()
            {
                View = sprite.Image.View,
                Source = sprite.Entry.Region,
                Alpha = sprite.Image.Alpha,
                Filter = sprite.Image.Sampler.Desc.MagFilter == Graphics.Abstractions.FilterMode.Nearest ? ImageFilter2D.Nearest : ImageFilter2D.Linear,
                TileX = ImageTileMode2D.Repeat,
                TileY = ImageTileMode2D.Clamp,
                PatternToLocal = Matrix3x2.CreateScale(floorWidth / sprite.Entry.Region.Height, outerWidth / sprite.Entry.Region.Height) * Matrix3x2.CreateTranslation(-(float)phase, -outerWidth / 2),
            });
            PaintGraph2D ink = opacity == 1 ? image : PaintGraph2D.Opacity(opacity, image);
            for (int pass = 0; pass < (gap > 0 ? 2 : 1); pass++)
            {
                float displacement = gap > 0 ? (pass == 0 ? -side : side) : 0;
                var builder = new PathBuilder2D();
                for (int i = 0; i < points.Length; i++)
                {
                    Vector2 position = points[i] + LateralOffset(path, i % path.Points.Length, ring, displacement);
                    if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || Math.Abs(position.X) > 1048576 || Math.Abs(position.Y) > 1048576)
                    {
                        throw new InvalidOperationException("Pattern stroke displacement exceeds logical coordinate capacity.");
                    }

                    if (i == 0)
                    {
                        builder.MoveTo(position);
                    }
                    else
                    {
                        builder.LineTo(position);
                    }
                }

                if (ring)
                {
                    builder.Close();
                }

                canvas?.StrokePath(builder.Build(), ink, paint.Stroke!);
            }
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

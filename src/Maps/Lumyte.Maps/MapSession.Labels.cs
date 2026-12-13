using System.Numerics;
using System.Runtime.CompilerServices;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Places bounded text and vector symbols without acquiring fonts or textures during recording.</summary>
public sealed partial class MapSession
{
    private static readonly ConditionalWeakTable<TextLayout2D, LabelLocalBounds> _labelBounds = new();

    private static DrawingOffset2D SourceLabelOffset(double x, double y, uint extent, MapTileId sourceId, Placement placement, int copy, Vector2 offset)
    {
        double count = 1 << sourceId.Zoom;
        double tileX = sourceId.X + ((placement.First + copy) * count);
        return new((((tileX + (x / extent)) / count) * placement.World) + offset.X, (((sourceId.Y + (y / extent)) / count) * placement.World) + offset.Y);
    }

    private static Rect2D OutlineBounds(Path2D path) => path.ControlBounds;

    private static LabelBox HorizontalInkBounds(TextLayout2D layout, Vector2 origin, double margin)
    {
        LabelLocalBounds local = _labelBounds.GetValue(layout, static value => new(value));
        if (!local.IsFinite)
        {
            return PlacementBounds(layout.Geometry.Select(geometry => new GlyphPlacement(geometry, Matrix3x2.CreateTranslation(origin))).ToArray(), margin);
        }

        return new((local.Edges.X + origin.X) - margin, (local.Edges.Y + origin.Y) - margin, (local.Edges.Z + origin.X) + margin, (local.Edges.W + origin.Y) + margin);
    }

    private static double SourceLineLength(MapTilePath path, double size, uint extent)
    {
        double length = 0;
        for (int index = 1; index < path.Points.Length; index++)
        {
            double dx = (double)path.Points[index].X - path.Points[index - 1].X;
            double dy = (double)path.Points[index].Y - path.Points[index - 1].Y;
            length += Math.Sqrt((dx * dx) + (dy * dy)) * size / extent;
        }

        return length;
    }

    private static double LineLength(Vector2[] points)
    {
        double length = 0;
        for (int index = 1; index < points.Length; index++)
        {
            double dx = (double)points[index].X - points[index - 1].X;
            double dy = (double)points[index].Y - points[index - 1].Y;
            length += Math.Sqrt((dx * dx) + (dy * dy));
        }

        return length;
    }

    private static (Vector2 Point, float Angle) PointOnLine(Vector2[] points, double distance)
    {
        for (int index = 1; index < points.Length; index++)
        {
            Vector2 a = points[index - 1];
            Vector2 b = points[index];
            double dx = (double)b.X - a.X;
            double dy = (double)b.Y - a.Y;
            double length = Math.Sqrt((dx * dx) + (dy * dy));
            if (length > 0 && (distance <= length || index == points.Length - 1))
            {
                double amount = Math.Clamp(distance / length, 0, 1);
                return (new((float)(a.X + (dx * amount)), (float)(a.Y + (dy * amount))), (float)Math.Atan2(dy, dx));
            }

            distance -= length;
        }

        return (points.Length == 0 ? default : points[0], 0);
    }

    private static GlyphPlacement[]? CurvedGlyphs(TextLayout2D layout, Vector2[] line, Vector2 offset, double centerDistance, bool keepUpright)
    {
        double length = LineLength(line);
        if (length < layout.Bounds.Width + 4 || layout.Geometry.Count == 0 || centerDistance < layout.Bounds.Width / 2 || centerDistance + (layout.Bounds.Width / 2) > length)
        {
            return null;
        }

        var placements = new GlyphPlacement[layout.Geometry.Count];
        float? previousAngle = null;
        for (int index = 0; index < placements.Length; index++)
        {
            TextGeometry2D glyph = layout.Geometry[index];
            Rect2D bounds = OutlineBounds(glyph.Path);
            var center = new Vector2(bounds.X + (bounds.Width / 2), layout.Bounds.Y + (layout.Bounds.Height / 2));
            double distance = centerDistance - (layout.Bounds.Width / 2) + center.X - layout.Bounds.X;
            (Vector2 point, float angle) = PointOnLine(line, distance);
            if ((keepUpright && Math.Abs(angle) > (Math.PI / 2) + 0.00001) || (previousAngle is { } previous && Math.Abs(Math.IEEERemainder(angle - previous, Math.PI * 2)) > Math.PI / 4))
            {
                return null;
            }

            previousAngle = angle;
            Matrix3x2 transform = Matrix3x2.CreateTranslation(-center) * Matrix3x2.CreateRotation(angle) * Matrix3x2.CreateTranslation(point + offset);
            placements[index] = new(glyph, transform);
        }

        return placements;
    }

    private static LabelBox PlacementBounds(GlyphPlacement[] placements, double margin)
    {
        double left = double.PositiveInfinity;
        double top = double.PositiveInfinity;
        double right = double.NegativeInfinity;
        double bottom = double.NegativeInfinity;
        foreach (GlyphPlacement placement in placements)
        {
            Rect2D bounds = OutlineBounds(placement.Geometry.Path);
            for (int corner = 0; corner < 4; corner++)
            {
                var point = Vector2.Transform(new((corner & 1) == 0 ? bounds.X : bounds.X + bounds.Width, (corner & 2) == 0 ? bounds.Y : bounds.Y + bounds.Height), placement.Transform);
                left = Math.Min(left, point.X);
                top = Math.Min(top, point.Y);
                right = Math.Max(right, point.X);
                bottom = Math.Max(bottom, point.Y);
            }
        }

        return new(left - margin, top - margin, right + margin, bottom + margin);
    }

    private static bool OwnsSourceAnchor(double x, double y, uint extent, MapTileId sourceId, MapTileId owner)
    {
        long factor = 1L << (owner.Zoom - sourceId.Zoom);
        Int128 left = (Int128)(owner.X - (sourceId.X * factor)) * extent;
        Int128 top = (Int128)(owner.Y - (sourceId.Y * factor)) * extent;
        var sourceX = (Int128)Math.Floor(x * factor);
        var sourceY = (Int128)Math.Floor(y * factor);
        return sourceX >= left && sourceX < left + extent && sourceY >= top && sourceY < top + extent;
    }

    private static (double X, double Y, double Angle) SourceAnchorAt(MapTilePath path, double fraction)
    {
        double remaining = SourceLineLength(path, 1, 1) * Math.Clamp(fraction, 0, 1);
        for (int index = 1; index < path.Points.Length; index++)
        {
            MapPoint a = path.Points[index - 1];
            MapPoint b = path.Points[index];
            double dx = (double)b.X - a.X;
            double dy = (double)b.Y - a.Y;
            double length = Math.Sqrt((dx * dx) + (dy * dy));
            if (length > 0 && (remaining <= length || index == path.Points.Length - 1))
            {
                double amount = Math.Clamp(remaining / length, 0, 1);
                return (a.X + (dx * amount), a.Y + (dy * amount), Math.Atan2(dy, dx));
            }

            remaining -= length;
        }

        return default;
    }

    private static bool InteriorAnchor(MapTileFeature feature, out (double X, double Y) anchor)
    {
        anchor = default;
        if (feature.Paths.Length == 0 || feature.Paths[0].Points.Length == 0)
        {
            return false;
        }

        double y = ((double)feature.Paths[0].Points.Min(point => point.Y) + feature.Paths[0].Points.Max(point => point.Y)) / 2;
        var intersections = new List<double>();
        foreach (MapTilePath path in feature.Paths)
        {
            for (int index = 0; index < path.Points.Length; index++)
            {
                MapPoint a = path.Points[index];
                MapPoint b = path.Points[(index + 1) % path.Points.Length];
                if ((a.Y > y) != (b.Y > y))
                {
                    intersections.Add(a.X + ((y - a.Y) * ((double)b.X - a.X) / ((double)b.Y - a.Y)));
                }
            }
        }

        intersections.Sort();
        double best = 0;
        for (int index = 1; index < intersections.Count; index += 2)
        {
            double width = intersections[index] - intersections[index - 1];
            if (width > best)
            {
                best = width;
                anchor = ((intersections[index] / 2) + (intersections[index - 1] / 2), y);
            }
        }

        return best > 0;
    }

    private static void PlaceLabels(IEnumerable<LabelFeatureCandidate> candidates, MapTileId sourceId, MapTileId owner, MapStyleLayer paint, Placement placement, int copy, double cameraX, double cameraY, Vector2 viewport, int maxLabels, LabelCollisionIndex accepted, Action<int, TextLayout2D, MapLabelStyle, Vector2, GlyphPlacement[]?, DrawingOffset2D> emit, Action<LabelBox>? observe, CancellationToken cancellationToken)
    {
        int ordinal = 0;
        void Record(TextLayout2D layout, MapLabelStyle style, Vector2 origin, GlyphPlacement[]? curved, DrawingOffset2D worldOrigin)
        {
            int identity = ordinal++;
            cancellationToken.ThrowIfCancellationRequested();
            if (TryAcceptLabel(layout, style, origin, curved, viewport, maxLabels, accepted, observe))
            {
                emit(identity, layout, style, origin, curved, worldOrigin);
            }
        }

        MapLabelStyle style = paint.Label!;
        foreach (LabelFeatureCandidate candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (accepted.Count >= maxLabels)
            {
                break;
            }

            MapTileFeature feature = candidate.Feature;
            TextLayout2D layout = candidate.Layout;
            if (style.Placement == MapLabelPlacement.Point)
            {
                foreach (MapTilePath path in feature.Paths)
                {
                    foreach (MapPoint point in path.Points)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (TryLabelAnchor(point, candidate.Extent, sourceId, owner, placement, copy, cameraX, cameraY, viewport, out Vector2 anchor))
                        {
                            Record(layout!, style, anchor + style.Offset, null, SourceLabelOffset(point.X, point.Y, candidate.Extent, sourceId, placement, copy, style.Offset));
                        }
                    }
                }
            }
            else if (style.Placement == MapLabelPlacement.PolygonInterior)
            {
                if (candidate.AreaAnchor is { } sourceAnchor && OwnsSourceAnchor(sourceAnchor.X, sourceAnchor.Y, candidate.Extent, sourceId, owner))
                {
                    Vector2 anchor = ProjectSourceAnchor(sourceAnchor.X, sourceAnchor.Y, candidate.Extent, sourceId, placement, copy, cameraX, cameraY, viewport);
                    Rect2D bounds = layout!.Bounds;
                    Vector2 offset = style.Offset - new Vector2(bounds.X + (bounds.Width / 2), bounds.Y + (bounds.Height / 2));
                    Record(layout, style, anchor + style.Offset - new Vector2(bounds.X + (bounds.Width / 2), bounds.Y + (bounds.Height / 2)), null, SourceLabelOffset(sourceAnchor.X, sourceAnchor.Y, candidate.Extent, sourceId, placement, copy, offset));
                }
            }
            else
            {
                for (int pathIndex = 0; pathIndex < feature.Paths.Length; pathIndex++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    MapTilePath path = feature.Paths[pathIndex];
                    SourceLabelLine? analysis = candidate.Lines?[pathIndex];
                    double length = analysis?.ScaledLength ?? SourceLineLength(path, placement.World / (1 << sourceId.Zoom), candidate.Extent);
                    if (length < layout!.Bounds.Width)
                    {
                        continue;
                    }

                    Vector2[] line = ProjectLabelPath(path, candidate.Extent, sourceId, placement);
                    Vector2 lineOrigin = ProjectSourceAnchor(path.Points[0].X, path.Points[0].Y, candidate.Extent, sourceId, placement, copy, cameraX, cameraY, viewport);
                    double middleAngle = analysis?.MiddleAngle ?? SourceAnchorAt(path, 0.5).Angle;
                    bool reversed = false;
                    double directionX = Math.Cos(middleAngle);
                    if (style.KeepUpright && (directionX < -0.000001 || (Math.Abs(directionX) <= 0.000001 && Math.Sin(middleAngle) < 0)))
                    {
                        Array.Reverse(line);
                        reversed = true;
                    }

                    double reserved = style.RepeatDistance > 0 ? 1 + Math.Ceiling(length / style.RepeatDistance) : 1;
                    int repeats = style.RepeatDistance > 0 ? (int)Math.Min(Math.Ceiling(length / style.RepeatDistance), reserved) : 1;
                    for (int repeat = 0; repeat < repeats; repeat++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        double distance = style.RepeatDistance > 0 ? Math.Min(style.RepeatDistance / 2, length / 2) + (repeat * (double)style.RepeatDistance) : length / 2;
                        double fraction = length > 0 ? distance / length : 0;
                        (double X, double Y, double Angle) sourceAnchor = analysis?.At(path, reversed ? 1 - fraction : fraction) ?? SourceAnchorAt(path, reversed ? 1 - fraction : fraction);
                        Vector2 anchor = ProjectSourceAnchor(sourceAnchor.X, sourceAnchor.Y, candidate.Extent, sourceId, placement, copy, cameraX, cameraY, viewport);
                        if (distance > length || !OwnsSourceAnchor(sourceAnchor.X, sourceAnchor.Y, candidate.Extent, sourceId, owner))
                        {
                            continue;
                        }

                        if (style.Placement == MapLabelPlacement.AlongLine)
                        {
                            GlyphPlacement[]? glyphs = CurvedGlyphs(layout, line, style.Offset, distance, style.KeepUpright);
                            if (glyphs is not null)
                            {
                                Record(layout, style, lineOrigin, glyphs, SourceLabelOffset(path.Points[0].X, path.Points[0].Y, candidate.Extent, sourceId, placement, copy, default));
                            }
                        }
                        else
                        {
                            Rect2D bounds = layout.Bounds;
                            Vector2 offset = style.Offset - new Vector2(bounds.X + (bounds.Width / 2), bounds.Y + (bounds.Height / 2));
                            Record(layout, style, anchor + style.Offset - new Vector2(bounds.X + (bounds.Width / 2), bounds.Y + (bounds.Height / 2)), null, SourceLabelOffset(sourceAnchor.X, sourceAnchor.Y, candidate.Extent, sourceId, placement, copy, offset));
                        }
                    }
                }
            }
        }
    }

    private static bool TryLabelAnchor(MapPoint point, uint extent, MapTileId sourceId, MapTileId owner, Placement placement, int copy, double cameraX, double cameraY, Vector2 viewport, out Vector2 anchor)
    {
        anchor = default;
        long factor = 1L << (owner.Zoom - sourceId.Zoom);
        Int128 left = (Int128)(owner.X - (sourceId.X * factor)) * extent;
        Int128 top = (Int128)(owner.Y - (sourceId.Y * factor)) * extent;
        Int128 x = (Int128)point.X * factor;
        Int128 y = (Int128)point.Y * factor;
        if (x < left || x >= left + extent || y < top || y >= top + extent)
        {
            return false;
        }

        anchor = ProjectSourceAnchor(point.X, point.Y, extent, sourceId, placement, copy, cameraX, cameraY, viewport);
        return true;
    }

    private static Vector2 ProjectSourceAnchor(double x, double y, uint extent, MapTileId sourceId, Placement placement, int copy, double cameraX, double cameraY, Vector2 viewport)
    {
        double count = 1 << sourceId.Zoom;
        double tileX = sourceId.X + ((placement.First + copy) * count);
        return new((float)(((((tileX + (x / extent)) / count) - cameraX) * placement.World) + (viewport.X / 2.0)), (float)(((((sourceId.Y + (y / extent)) / count) - cameraY) * placement.World) + (viewport.Y / 2.0)));
    }

    private static Vector2[] ProjectLabelPath(MapTilePath path, uint extent, MapTileId sourceId, Placement placement)
    {
        double scale = placement.World / (1 << sourceId.Zoom) / extent;
        MapPoint origin = path.Points[0];
        return path.Points.Select(point => new Vector2((float)((point.X - (double)origin.X) * scale), (float)((point.Y - (double)origin.Y) * scale))).ToArray();
    }

    private static bool TryAcceptLabel(TextLayout2D layout, MapLabelStyle style, Vector2 origin, GlyphPlacement[]? curved, Vector2 viewport, int maxLabels, LabelCollisionIndex accepted, Action<LabelBox>? observe)
    {
        if (accepted.Count >= maxLabels || layout.Geometry.Count == 0)
        {
            return false;
        }

        LabelBox ink = curved is null ? HorizontalInkBounds(layout, origin, (double)style.HaloWidth / 2) : PlacementBounds(curved, (double)style.HaloWidth / 2);
        if (curved is not null)
        {
            ink = new(ink.Left + origin.X, ink.Top + origin.Y, ink.Right + origin.X, ink.Bottom + origin.Y);
        }

        observe?.Invoke(ink);
        LabelBox bounds = new(ink.Left - style.CollisionPadding, ink.Top - style.CollisionPadding, ink.Right + style.CollisionPadding, ink.Bottom + style.CollisionPadding);
        if (ink.Left >= viewport.X || ink.Right <= 0 || ink.Top >= viewport.Y || ink.Bottom <= 0
            || (style.AvoidCollisions && accepted.Intersects(bounds)))
        {
            return false;
        }

        accepted.Add(bounds);
        return true;
    }

    private void RecordLabels(DrawingCanvas2D canvas, MapStyleLayer paint, DrawItem item, Placement placement, int copy, double cameraX, double cameraY, LabelCollisionIndex accepted, Action<int, TextLayout2D, MapLabelStyle, Vector2, GlyphPlacement[]?, DrawingOffset2D>? emit = null, Action<LabelBox>? observe = null)
        => PlaceLabels(
            LabelCandidates(item.Entry, paint),
            item.Entry.Id,
            item.Owner,
            paint,
            placement,
            copy,
            cameraX,
            cameraY,
            _viewport,
            _options.MaxLabels,
            accepted,
            emit ?? ((_, layout, style, origin, curved, _) => DrawAcceptedLabel(canvas, layout, style, origin, curved)),
            observe,
            CancellationToken.None);

    private Vector2 ProjectSourceAnchor(double x, double y, uint extent, DrawItem item, Placement placement, int copy, double cameraX, double cameraY)
        => ProjectSourceAnchor(x, y, extent, item.Entry.Id, placement, copy, cameraX, cameraY, _viewport);

    private void DrawAcceptedLabel(DrawingCanvas2D canvas, TextLayout2D layout, MapLabelStyle style, Vector2 origin, GlyphPlacement[]? curved)
    {
        GlyphPlacement[]? placements = curved;
        canvas.Save();
        try
        {
            if (TryRecordLabelContent(canvas, layout, style, origin, curved))
            {
                return;
            }

            if (curved is not null)
            {
                canvas.ConcatTransform(Matrix3x2.CreateTranslation(origin));
            }

            placements ??= layout.Geometry.Select(geometry => new GlyphPlacement(geometry, Matrix3x2.CreateTranslation(origin))).ToArray();
            for (int pass = style.HaloWidth > 0 ? 0 : 1; pass < 2; pass++)
            {
                foreach (GlyphPlacement placement in placements)
                {
                    canvas.Save();
                    try
                    {
                        canvas.ConcatTransform(placement.Transform);
                        if (pass == 0)
                        {
                            canvas.StrokePath(placement.Geometry.Path, style.HaloColor, new StrokeStyle2D { Width = style.HaloWidth, Join = LineJoin2D.Round });
                        }
                        else
                        {
                            canvas.FillPath(placement.Geometry.Path, placement.Geometry.Paint);
                        }
                    }
                    finally
                    {
                        canvas.Restore();
                    }
                }
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    private readonly record struct GlyphPlacement(TextGeometry2D Geometry, Matrix3x2 Transform);

    private readonly record struct LabelBox(double Left, double Top, double Right, double Bottom);

    private sealed class LabelLocalBounds
    {
        internal LabelLocalBounds(TextLayout2D layout)
        {
            var edges = new Vector4(float.PositiveInfinity, float.PositiveInfinity, float.NegativeInfinity, float.NegativeInfinity);
            bool finite = true;
            foreach (TextGeometry2D geometry in layout.Geometry)
            {
                Rect2D bounds = geometry.Path.ControlBounds;
                float right = bounds.X + bounds.Width, bottom = bounds.Y + bounds.Height;
                finite &= float.IsFinite(bounds.X) && float.IsFinite(bounds.Y) && float.IsFinite(right) && float.IsFinite(bottom);
                edges = new(MathF.Min(edges.X, bounds.X), MathF.Min(edges.Y, bounds.Y), MathF.Max(edges.Z, right), MathF.Max(edges.W, bottom));
            }

            Edges = edges;
            IsFinite = finite;
        }

        internal Vector4 Edges { get; }

        internal bool IsFinite { get; }
    }
}

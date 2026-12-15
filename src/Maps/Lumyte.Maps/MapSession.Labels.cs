using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Places bounded text and vector symbols without acquiring fonts or textures during recording.</summary>
public sealed partial class MapSession
{
    private static bool IsColorSpritePlacement(MapLabelStyle style, GlyphPlacement[] placements)
        => placements.Length > 0 && style.TryGetRasterSprite(placements[0].Geometry, out MapPreparedSprite? sprite) && sprite!.SdfEncoding is null;

    private static Rect2D OutlineBounds(Path2D path)
    {
        float left = float.PositiveInfinity;
        float top = float.PositiveInfinity;
        float right = float.NegativeInfinity;
        float bottom = float.NegativeInfinity;
        foreach (PathSegment2D segment in path.Segments)
        {
            int count = segment.Verb == PathVerb2D.Close ? 0 : segment.Verb == PathVerb2D.Cubic ? 3 : segment.Verb == PathVerb2D.Quadratic ? 2 : 1;
            for (int index = 0; index < count; index++)
            {
                Vector2 point = index == 0 ? segment.P0 : index == 1 ? segment.P1 : segment.P2;
                left = Math.Min(left, point.X);
                top = Math.Min(top, point.Y);
                right = Math.Max(right, point.X);
                bottom = Math.Max(bottom, point.Y);
            }
        }

        return float.IsFinite(left) ? new(left, top, right - left, bottom - top) : default;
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

    private static GlyphPlacement[]? CurvedGlyphs(TextLayout2D layout, Vector2[] line, Vector2 offset, double centerDistance, bool keepUpright, float maxAngle, float scale, Vector2 lineOffset, float rotation, bool tangentAlignment)
    {
        centerDistance += lineOffset.X * (double)scale;
        double length = LineLength(line);
        double scaledWidth = layout.Bounds.Width * (double)scale;
        if (length < scaledWidth + 4 || layout.Geometry.Count == 0 || centerDistance < scaledWidth / 2 || centerDistance + (scaledWidth / 2) > length)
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
            double distance = centerDistance - (scaledWidth / 2) + ((center.X - (double)layout.Bounds.X) * scale);
            (Vector2 point, float angle) = PointOnLine(line, distance);
            if ((keepUpright && Math.Abs(angle) > (Math.PI / 2) + 0.00001) || (tangentAlignment && previousAngle is { } previous && Math.Abs(Math.IEEERemainder(angle - previous, Math.PI * 2)) > maxAngle * Math.PI / 180))
            {
                return null;
            }

            previousAngle = angle;
            point += new Vector2(-MathF.Sin(angle), MathF.Cos(angle)) * (lineOffset.Y * scale);
            Matrix3x2 transform = Matrix3x2.CreateTranslation(-center) * Matrix3x2.CreateScale(scale) * Matrix3x2.CreateRotation((tangentAlignment ? angle : 0) + (rotation * MathF.PI / 180)) * Matrix3x2.CreateTranslation(point + (offset * scale));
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
            if (placement.OwnershipClip is { } ownership)
            {
                for (int corner = 0; corner < 4; corner++)
                {
                    var position = new Vector2((corner & 1) == 0 ? ownership.X : ownership.Z, (corner & 2) == 0 ? ownership.Y : ownership.W);
                    var point = Vector2.Transform(position, placement.OwnershipFrame);
                    left = Math.Min(left, point.X);
                    top = Math.Min(top, point.Y);
                    right = Math.Max(right, point.X);
                    bottom = Math.Max(bottom, point.Y);
                }

                continue;
            }

            Rect2D bounds = OutlineBounds(placement.Geometry.Path);
            foreach (Vector2 corner in new Vector2[] { new(bounds.X, bounds.Y), new(bounds.X + bounds.Width, bounds.Y), new(bounds.X, bounds.Y + bounds.Height), new(bounds.X + bounds.Width, bounds.Y + bounds.Height) })
            {
                var point = Vector2.Transform(corner, placement.Transform);
                left = Math.Min(left, point.X);
                top = Math.Min(top, point.Y);
                right = Math.Max(right, point.X);
                bottom = Math.Max(bottom, point.Y);
            }
        }

        return new(left - margin, top - margin, right + margin, bottom + margin);
    }

    private static bool OwnsSourceAnchor(double x, double y, uint extent, DrawItem item)
    {
        long factor = 1L << (item.Owner.Zoom - item.Entry.Id.Zoom);
        Int128 left = (Int128)(item.Owner.X - (item.Entry.Id.X * factor)) * extent;
        Int128 top = (Int128)(item.Owner.Y - (item.Entry.Id.Y * factor)) * extent;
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

    private void RecordLabels(DrawingCanvas2D canvas, MapStyleLayer paint, DrawItem item, Placement placement, int copy, double cameraX, double cameraY, List<LabelBox> accepted)
    {
        foreach (MapTileLayer layer in item.Entry.Lease!.Value.Layers)
        {
            if (layer.Name != paint.SourceLayer)
            {
                continue;
            }

            LabelBox? tileBounds = null;
            if (paint.Rule?.ResolveAvoidSymbolEdges(Camera.Zoom) == true)
            {
                Vector2 first = ProjectSourceAnchor(0, 0, layer.Extent, item, placement, copy, cameraX, cameraY);
                Vector2 last = ProjectSourceAnchor(layer.Extent, layer.Extent, layer.Extent, item, placement, copy, cameraX, cameraY);
                tileBounds = new(first.X, first.Y, last.X, last.Y);
            }

            foreach (MapTileFeature feature in OrderedGeometryFeatures(layer, paint))
            {
                RecordLabelFeature(canvas, paint, item, placement, copy, cameraX, cameraY, accepted, layer, feature, tileBounds);
            }
        }
    }

    private void RecordLabelFeature(DrawingCanvas2D canvas, MapStyleLayer paint, DrawItem item, Placement placement, int copy, double cameraX, double cameraY, List<LabelBox> accepted, MapTileLayer layer, MapTileFeature feature, LabelBox? tileBounds)
    {
        MapLabelStyle style = paint.Label!;
        float repeatDistance = style.ResolveRepeatDistance(Camera.Zoom);
        bool keepUpright = style.ResolveKeepUpright(Camera.Zoom);
        float maxAngle = style.ResolveMaxAngle(Camera.Zoom);
        MapSymbolRotationAlignment alignment = style.ResolveRotationAlignment(Camera.Zoom);
        bool mapAligned = alignment == MapSymbolRotationAlignment.Map;
        bool followsLine = style.Placement != MapLabelPlacement.AlongLine || alignment != MapSymbolRotationAlignment.Viewport;
        if (accepted.Count >= _options.MaxLabels || !Eligible(feature, paint))
        {
            return;
        }

        if (style.IsRigidLineSymbol && paint.CompanionLabel is not null)
        {
            RecordPairedLines(canvas, paint, feature, item, placement, copy, cameraX, cameraY, accepted, layer, tileBounds);
            return;
        }

        bool primaryAvailable = style.TryGet(feature, Camera.Zoom, out TextLayout2D? layout, out _);
        if (!primaryAvailable && paint.CompanionLabel is null)
        {
            return;
        }

        if (style.Placement == MapLabelPlacement.Point)
        {
            foreach (MapTilePath path in feature.Paths)
            {
                foreach (MapPoint point in path.Points)
                {
                    if (TryLabelAnchor(point, layer.Extent, item, placement, copy, cameraX, cameraY, out Vector2 anchor))
                    {
                        _symbolAnchorY = anchor.Y;
                        if (paint.CompanionLabel is not null)
                        {
                            RecordPairedPoint(canvas, paint, feature, anchor, accepted, tileBounds);
                            continue;
                        }

                        for (int candidate = 0; candidate < Math.Max(1, style.VariableAnchors.Count); candidate++)
                        {
                            Vector2 offset = style.VariableAnchors.Count == 0 ? style.PointOffset(layout!, feature, Camera.Zoom) : style.VariablePointOffset(layout!, feature, Camera.Zoom, candidate);
                            Matrix3x2 transform = Matrix3x2.CreateTranslation(offset)
                                * Matrix3x2.CreateScale(style.ResolvePointScale(feature, Camera.Zoom))
                                * Matrix3x2.CreateRotation(style.ResolvePointRotation(feature, Camera.Zoom) * MathF.PI / 180)
                                * Matrix3x2.CreateTranslation(anchor);
                            GlyphPlacement[] glyphs = layout!.Geometry.Select(geometry => new GlyphPlacement(geometry, transform)).ToArray();
                            if (RecordLabel(canvas, layout, style, feature, default, glyphs, accepted, tileBounds))
                            {
                                break;
                            }
                        }
                    }
                }
            }
        }
        else if (style.Placement == MapLabelPlacement.PolygonInterior)
        {
            if (InteriorAnchor(feature, out (double X, double Y) sourceAnchor) && OwnsSourceAnchor(sourceAnchor.X, sourceAnchor.Y, layer.Extent, item))
            {
                Vector2 anchor = ProjectSourceAnchor(sourceAnchor.X, sourceAnchor.Y, layer.Extent, item, placement, copy, cameraX, cameraY);
                _symbolAnchorY = anchor.Y;
                Rect2D bounds = layout!.Bounds;
                RecordLabel(canvas, layout, style, feature, anchor + style.Offset - new Vector2(bounds.X + (bounds.Width / 2), bounds.Y + (bounds.Height / 2)), null, accepted, tileBounds);
            }
        }
        else
        {
            if (layout is null)
            {
                return;
            }

            foreach (MapTilePath path in feature.Paths)
            {
                Vector2[] line = ProjectLabelPath(path, layer.Extent, item, placement, copy, cameraX, cameraY);
                double length = SourceLineLength(path, placement.World / (1 << item.Entry.Id.Zoom), layer.Extent);
                float scale = style.ResolvePointScale(feature, Camera.Zoom);
                if (line.Length < 2 || length <= 0 || (followsLine && !style.IsRigidLineSymbol && length < layout!.Bounds.Width * (double)scale))
                {
                    continue;
                }

                double middleAngle = SourceAnchorAt(path, 0.5).Angle;
                bool reversed = false;
                double directionX = Math.Cos(middleAngle);
                if ((mapAligned || style.Placement != MapLabelPlacement.AlongLine) && keepUpright && (directionX < -0.000001 || (Math.Abs(directionX) <= 0.000001 && Math.Sin(middleAngle) < 0)))
                {
                    Array.Reverse(line);
                    reversed = true;
                }

                double reserved = repeatDistance > 0 ? 1 + Math.Ceiling(SourceLineLength(path, placement.World / (1 << item.Entry.Id.Zoom), layer.Extent) / repeatDistance) : 1;
                int repeats = repeatDistance > 0 ? (int)Math.Min(Math.Ceiling(length / repeatDistance), reserved) : 1;
                for (int repeat = 0; repeat < repeats; repeat++)
                {
                    double distance = repeatDistance > 0 ? Math.Min(repeatDistance / 2, length / 2) + (repeat * (double)repeatDistance) : length / 2;
                    double fraction = length > 0 ? distance / length : 0;
                    (double X, double Y, double Angle) sourceAnchor = SourceAnchorAt(path, reversed ? 1 - fraction : fraction);
                    Vector2 anchor = ProjectSourceAnchor(sourceAnchor.X, sourceAnchor.Y, layer.Extent, item, placement, copy, cameraX, cameraY);
                    _symbolAnchorY = anchor.Y;
                    if (distance > length || !OwnsSourceAnchor(sourceAnchor.X, sourceAnchor.Y, layer.Extent, item))
                    {
                        continue;
                    }

                    if (style.IsRigidLineSymbol)
                    {
                        float tangent = mapAligned ? PointOnLine(line, distance).Angle : 0;
                        Vector2 lineOffset = style.ResolveLineOffset(feature, Camera.Zoom);
                        Vector2 shifted = anchor + Vector2.TransformNormal(lineOffset * scale, Matrix3x2.CreateRotation(tangent));
                        GlyphPlacement[] glyphs = PointGlyphs(style, layout, feature, shifted, extraRotation: tangent, includeScreenTranslation: false);
                        RecordLabel(canvas, layout, style, feature, default, glyphs, accepted, tileBounds);
                    }
                    else if (style.Placement == MapLabelPlacement.AlongLine)
                    {
                        float rotation = style.ResolvePointRotation(feature, Camera.Zoom);
                        Vector2 lineOffset = style.ResolveLineOffset(feature, Camera.Zoom);
                        GlyphPlacement[]? glyphs = followsLine
                            ? CurvedGlyphs(layout!, line, style.Offset, distance, mapAligned && keepUpright, maxAngle, scale, lineOffset, rotation, mapAligned)
                            : PointGlyphs(style, layout!, feature, anchor + Vector2.TransformNormal(lineOffset * scale, Matrix3x2.CreateRotation(rotation * MathF.PI / 180)), includeScreenTranslation: false);
                        if (glyphs is not null)
                        {
                            RecordLabel(canvas, layout, style, feature, default, glyphs, accepted, tileBounds);
                        }
                    }
                    else
                    {
                        Rect2D bounds = layout.Bounds;
                        RecordLabel(canvas, layout, style, feature, anchor + style.Offset - new Vector2(bounds.X + (bounds.Width / 2), bounds.Y + (bounds.Height / 2)), null, accepted, tileBounds);
                    }
                }
            }
        }
    }

    private Vector2 ProjectSourceAnchor(double x, double y, uint extent, DrawItem item, Placement placement, int copy, double cameraX, double cameraY)
    {
        double count = 1 << item.Entry.Id.Zoom;
        double tileX = item.Entry.Id.X + ((placement.First + copy) * count);
        return new((float)(((((tileX + (x / extent)) / count) - cameraX) * placement.World) + (_viewport.X / 2.0)), (float)(((((item.Entry.Id.Y + (y / extent)) / count) - cameraY) * placement.World) + (_viewport.Y / 2.0)));
    }

    private Vector2[] ProjectLabelPath(MapTilePath path, uint extent, DrawItem item, Placement placement, int copy, double cameraX, double cameraY)
    {
        double count = 1 << item.Entry.Id.Zoom;
        double x = item.Entry.Id.X + ((placement.First + copy) * count);
        var result = new Vector2[path.Points.Length];
        for (int index = 0; index < result.Length; index++)
        {
            MapPoint point = path.Points[index];
            result[index] = new((float)(((((x + ((double)point.X / extent)) / count) - cameraX) * placement.World) + (_viewport.X / 2.0)), (float)(((((item.Entry.Id.Y + ((double)point.Y / extent)) / count) - cameraY) * placement.World) + (_viewport.Y / 2.0)));
        }

        return result;
    }

    private bool RecordLabel(DrawingCanvas2D canvas, TextLayout2D layout, MapLabelStyle style, MapTileFeature feature, Vector2 origin, GlyphPlacement[]? curved, List<LabelBox> accepted, LabelBox? tileBounds)
    {
        if (accepted.Count >= _options.MaxLabels || layout.Geometry.Count == 0)
        {
            return false;
        }

        GlyphPlacement[] placements = curved ?? layout.Geometry.Select(geometry => new GlyphPlacement(geometry, Matrix3x2.CreateTranslation(origin))).ToArray();
        Vector2 screenTranslation = style.ResolveScreenTranslation(Camera.Zoom);
        if (screenTranslation != Vector2.Zero)
        {
            var translation = Matrix3x2.CreateTranslation(screenTranslation);
            for (int i = 0; i < placements.Length; i++)
            {
                placements[i] = placements[i] with { Transform = placements[i].Transform * translation };
            }
        }

        LabelBox ink = PlacementBounds(placements, LabelEffectMargin(style, feature, placements));
        Vector4 padding = style.ResolveCollisionPadding(feature, Camera.Zoom);
        LabelBox bounds = new(ink.Left - padding.W, ink.Top - padding.X, ink.Right + padding.Y, ink.Bottom + padding.Z);
        if (tileBounds is { } tile && (bounds.Left < tile.Left || bounds.Right > tile.Right || bounds.Top < tile.Top || bounds.Bottom > tile.Bottom))
        {
            return false;
        }

        if (ink.Left >= _viewport.X || ink.Right <= 0 || ink.Top >= _viewport.Y || ink.Bottom <= 0
            || HasSymbolCollision(bounds, style, accepted))
        {
            return false;
        }

        accepted.Add(AcceptedSymbolBounds(bounds, style));
        DrawPlacedLabel(canvas, style, feature, placements);

        return true;
    }

    private GlyphPlacement[] PointGlyphs(MapLabelStyle style, TextLayout2D layout, MapTileFeature feature, Vector2 anchor, int candidate = -1, float extraRotation = 0, bool includeScreenTranslation = true)
    {
        Vector2 offset = candidate < 0 ? style.PointOffset(layout, feature, Camera.Zoom) : style.VariablePointOffset(layout, feature, Camera.Zoom, candidate);
        Matrix3x2 transform = Matrix3x2.CreateTranslation(offset)
            * Matrix3x2.CreateScale(style.ResolvePointScale(feature, Camera.Zoom))
            * Matrix3x2.CreateRotation((style.ResolvePointRotation(feature, Camera.Zoom) * MathF.PI / 180) + extraRotation)
            * Matrix3x2.CreateTranslation(anchor + (includeScreenTranslation ? style.ResolveScreenTranslation(Camera.Zoom) : Vector2.Zero));
        return layout.Geometry.Select(geometry => new GlyphPlacement(geometry, transform)).ToArray();
    }

    private LabelBox PaddedBounds(GlyphPlacement[] placements, MapLabelStyle style, MapTileFeature feature)
    {
        LabelBox ink = PlacementBounds(placements, LabelEffectMargin(style, feature, placements));
        Vector4 padding = style.ResolveCollisionPadding(feature, Camera.Zoom);
        return new(ink.Left - padding.W, ink.Top - padding.X, ink.Right + padding.Y, ink.Bottom + padding.Z);
    }

    private double LabelEffectMargin(MapLabelStyle style, MapTileFeature feature, GlyphPlacement[] placements)
        => IsColorSpritePlacement(style, placements) ? 0 : (((double)style.ResolveHaloWidth(feature, Camera.Zoom) / 2) + style.ResolveSdfHaloBlur(feature, Camera.Zoom)) * style.ResolvePointScale(feature, Camera.Zoom);

    private LabelBox AcceptedSymbolBounds(LabelBox bounds, MapLabelStyle style)
        => bounds with { IgnorePlacement = style.ResolveIgnorePlacement(Camera.Zoom), Overlap = style.ResolveOverlap(Camera.Zoom) };

    private bool HasSymbolCollision(LabelBox bounds, MapLabelStyle style, List<LabelBox> accepted)
    {
        MapSymbolOverlap mode = style.ResolveOverlap(Camera.Zoom);
        return mode != MapSymbolOverlap.Always && accepted.Any(other => !other.IgnorePlacement &&
            (mode == MapSymbolOverlap.Never || other.Overlap == MapSymbolOverlap.Never) &&
            bounds.Left < other.Right && bounds.Right > other.Left && bounds.Top < other.Bottom && bounds.Bottom > other.Top);
    }

    private bool PairComponentFits(LabelBox bounds, MapLabelStyle style, MapTileFeature feature, List<LabelBox> accepted, LabelBox? tile)
    {
        Vector4 padding = style.ResolveCollisionPadding(feature, Camera.Zoom);
        return bounds.Left + padding.W < _viewport.X && bounds.Right - padding.Y > 0 && bounds.Top + padding.X < _viewport.Y && bounds.Bottom - padding.Z > 0
            && (tile is null || (bounds.Left >= tile.Value.Left && bounds.Right <= tile.Value.Right && bounds.Top >= tile.Value.Top && bounds.Bottom <= tile.Value.Bottom))
            && !HasSymbolCollision(bounds, style, accepted);
    }

    private void RecordPairedPoint(DrawingCanvas2D canvas, MapStyleLayer paint, MapTileFeature feature, Vector2 anchor, List<LabelBox> accepted, LabelBox? tile)
    {
        MapLabelStyle icon = paint.Label!;
        MapLabelStyle text = paint.CompanionLabel!;
        bool iconAvailable = icon.TryGet(feature, Camera.Zoom, out TextLayout2D? iconLayout, out _) && iconLayout!.Geometry.Count > 0;
        bool textAvailable = text.TryGet(feature, Camera.Zoom, out TextLayout2D? textLayout, out _) && textLayout!.Geometry.Count > 0;
        if (paint.IconTextFit != MapIconTextFit.None && textAvailable && text.VariableAnchors.Count > 0)
        {
            RecordVariableFittedPair(canvas, paint, feature, anchor, accepted, tile, iconAvailable ? iconLayout : null, textLayout!);
            return;
        }

        GlyphPlacement[] iconGlyphs = iconAvailable
            ? paint.IconTextFit != MapIconTextFit.None && textAvailable ? FittedIconGlyphs(paint, iconLayout!, textLayout!, feature, anchor) : PointGlyphs(icon, iconLayout!, feature, anchor)
            : [];
        LabelBox iconBounds = iconAvailable ? PaddedBounds(iconGlyphs, icon, feature) : default;
        bool iconFits = iconAvailable && PairComponentFits(iconBounds, icon, feature, accepted, tile);
        if (!iconFits && !paint.ResolveIconOptional(Camera.Zoom))
        {
            return;
        }

        if (textAvailable)
        {
            for (int candidate = 0; candidate < Math.Max(1, text.VariableAnchors.Count); candidate++)
            {
                GlyphPlacement[] textGlyphs = PointGlyphs(text, textLayout!, feature, anchor, text.VariableAnchors.Count == 0 ? -1 : candidate);
                LabelBox textBounds = PaddedBounds(textGlyphs, text, feature);
                if (!PairComponentFits(textBounds, text, feature, accepted, tile) || accepted.Count > _options.MaxLabels - (iconFits ? 1 : 0) - 1)
                {
                    continue;
                }

                if (iconFits)
                {
                    accepted.Add(AcceptedSymbolBounds(iconBounds, icon));
                    DrawPlacedLabel(canvas, icon, feature, iconGlyphs);
                }

                accepted.Add(AcceptedSymbolBounds(textBounds, text));
                DrawPlacedLabel(canvas, text, feature, textGlyphs);
                return;
            }
        }

        if (paint.ResolveTextOptional(Camera.Zoom) && iconFits && accepted.Count < _options.MaxLabels)
        {
            accepted.Add(AcceptedSymbolBounds(iconBounds, icon));
            DrawPlacedLabel(canvas, icon, feature, iconGlyphs);
        }
    }

    private void RecordVariableFittedPair(DrawingCanvas2D canvas, MapStyleLayer paint, MapTileFeature feature, Vector2 anchor, List<LabelBox> accepted, LabelBox? tile, TextLayout2D? iconLayout, TextLayout2D textLayout)
    {
        if (iconLayout is null && !paint.ResolveIconOptional(Camera.Zoom))
        {
            return;
        }

        MapLabelStyle icon = paint.Label!;
        MapLabelStyle text = paint.CompanionLabel!;
        GlyphPlacement[]? iconFallback = null;
        GlyphPlacement[]? textFallback = null;
        LabelBox iconFallbackBounds = default;
        LabelBox textFallbackBounds = default;
        for (int candidate = 0; candidate < text.VariableAnchors.Count; candidate++)
        {
            GlyphPlacement[] textGlyphs = PointGlyphs(text, textLayout, feature, anchor, candidate);
            LabelBox textBounds = PaddedBounds(textGlyphs, text, feature);
            bool textFits = PairComponentFits(textBounds, text, feature, accepted, tile);
            GlyphPlacement[] iconGlyphs = iconLayout is null ? [] : FittedIconGlyphs(paint, iconLayout, textLayout, feature, anchor, candidate);
            LabelBox iconBounds = iconLayout is null ? default : PaddedBounds(iconGlyphs, icon, feature);
            bool iconFits = iconLayout is not null && PairComponentFits(iconBounds, icon, feature, accepted, tile);
            if (textFits && iconFits && accepted.Count <= _options.MaxLabels - 2)
            {
                accepted.Add(AcceptedSymbolBounds(iconBounds, icon));
                DrawPlacedLabel(canvas, icon, feature, iconGlyphs);
                accepted.Add(AcceptedSymbolBounds(textBounds, text));
                DrawPlacedLabel(canvas, text, feature, textGlyphs);
                return;
            }

            if (textFits && paint.ResolveIconOptional(Camera.Zoom) && textFallback is null)
            {
                textFallback = textGlyphs;
                textFallbackBounds = textBounds;
            }

            if (iconFits && paint.ResolveTextOptional(Camera.Zoom) && iconFallback is null)
            {
                iconFallback = iconGlyphs;
                iconFallbackBounds = iconBounds;
            }
        }

        // Prefer a complete pair anywhere in the bounded list before optional single-member fallback.
        if (accepted.Count >= _options.MaxLabels)
        {
            return;
        }

        if (textFallback is not null)
        {
            accepted.Add(AcceptedSymbolBounds(textFallbackBounds, text));
            DrawPlacedLabel(canvas, text, feature, textFallback);
        }
        else if (iconFallback is not null)
        {
            accepted.Add(AcceptedSymbolBounds(iconFallbackBounds, icon));
            DrawPlacedLabel(canvas, icon, feature, iconFallback);
        }
    }

    private void DrawPlacedLabel(DrawingCanvas2D canvas, MapLabelStyle style, MapTileFeature feature, GlyphPlacement[] placements)
    {
        if (_pendingSymbolDraws is not null)
        {
            if (_pendingSymbolDraws.Count >= _options.MaxLabelCandidates)
            {
                throw new InvalidOperationException("Symbol painter queue exceeds its preflight candidate reservation.");
            }

            _pendingSymbolDraws.Add(new(style, feature, placements, _symbolAnchorY, _pendingSymbolDraws.Count));
            return;
        }

        DrawPlacedLabelCore(canvas, style, feature, placements);
    }

    private void DrawPlacedLabelCore(DrawingCanvas2D canvas, MapLabelStyle style, MapTileFeature feature, GlyphPlacement[] placements)
    {
        Lumyte.Mathematics.Colors.SRgba<float>? colorOverride = style.ResolveColor(feature, Camera.Zoom);
        PaintGraph2D? fillOverride = colorOverride is { } color ? PaintGraph2D.Solid(color) : null;
        for (int pass = !IsColorSpritePlacement(style, placements) && (style.ResolveHaloWidth(feature, Camera.Zoom) > 0 || style.ResolveSdfHaloBlur(feature, Camera.Zoom) > 0) ? 0 : 1; pass < 2; pass++)
        {
            foreach (GlyphPlacement placement in placements)
            {
                canvas.Save();
                try
                {
                    if (placement.OwnershipClip is { } ownership)
                    {
                        canvas.ConcatTransform(placement.OwnershipFrame);
                        canvas.ClipOwnershipRect(new Vector2(ownership.X, ownership.Y), new Vector2(ownership.Z, ownership.W));
                    }

                    canvas.ConcatTransform(placement.Transform);

                    if (style.TryGetRasterSprite(placement.Geometry, out MapPreparedSprite? sprite))
                    {
                        float opacity = style.ResolveColorOpacity(feature, Camera.Zoom);
                        if (sprite!.SdfEncoding is not null)
                        {
                            PaintGraph2D ink = pass == 0 ? PaintGraph2D.Solid(style.ResolveHaloColor(feature, Camera.Zoom)) : fillOverride!;
                            float radius = pass == 0 ? style.ResolveHaloWidth(feature, Camera.Zoom) / 2 : 0;
                            float blur = pass == 0 ? style.ResolveSdfHaloBlur(feature, Camera.Zoom) : 0;
                            Path2D path = placement.Geometry.Path;
                            if (style.TryGetGlyphCoordinates(placement.Geometry, out Vector2 glyphOrigin, out Path2D? localPath))
                            {
                                canvas.Translate(glyphOrigin);
                                path = localPath!;
                            }

                            canvas.FillPath(path, sprite.SdfPaint(ink, radius, blur));
                        }
                        else if (opacity == 1)
                        {
                            canvas.DrawImage(sprite!.Image, sprite.Entry.Region, new(0, 0, sprite.Entry.LogicalWidth, sprite.Entry.LogicalHeight));
                        }
                        else if (opacity > 0)
                        {
                            canvas.FillPath(placement.Geometry.Path, PaintGraph2D.Opacity(opacity, sprite!.OpacityPaint));
                        }
                    }
                    else if (pass == 0)
                    {
                        canvas.StrokePath(placement.Geometry.Path, style.ResolveHaloColor(feature, Camera.Zoom), new StrokeStyle2D { Width = style.ResolveHaloWidth(feature, Camera.Zoom), Join = LineJoin2D.Round });
                    }
                    else
                    {
                        canvas.FillPath(placement.Geometry.Path, fillOverride ?? placement.Geometry.Paint);
                    }
                }
                finally
                {
                    canvas.Restore();
                }
            }
        }
    }

    private readonly record struct GlyphPlacement(TextGeometry2D Geometry, Matrix3x2 Transform)
    {
        public Vector4? OwnershipClip { get; init; }

        public Matrix3x2 OwnershipFrame { get; init; } = Matrix3x2.Identity;
    }

    private readonly record struct LabelBox(double Left, double Top, double Right, double Bottom, bool IgnorePlacement = false, MapSymbolOverlap Overlap = MapSymbolOverlap.Never);
}

using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Shared source anchors with independent rigid-icon and shaped-text line transforms.</summary>
public sealed partial class MapSession
{
    private void RecordPairedLines(DrawingCanvas2D canvas, MapStyleLayer paint, MapTileFeature feature, DrawItem item, Placement placement, int copy, double cameraX, double cameraY, List<LabelBox> accepted, MapTileLayer layer, LabelBox? tile)
    {
        MapLabelStyle icon = paint.Label!;
        MapLabelStyle text = paint.CompanionLabel!;
        _ = icon.TryGet(feature, Camera.Zoom, out TextLayout2D? iconLayout, out _);
        _ = text.TryGet(feature, Camera.Zoom, out TextLayout2D? textLayout, out _);
        float spacing = icon.ResolveRepeatDistance(Camera.Zoom);
        foreach (MapTilePath path in feature.Paths)
        {
            Vector2[] line = ProjectLabelPath(path, layer.Extent, item, placement, copy, cameraX, cameraY);
            double length = SourceLineLength(path, placement.World / (1 << item.Entry.Id.Zoom), layer.Extent);
            if (line.Length < 2 || length <= 0)
            {
                continue;
            }

            double angle = SourceAnchorAt(path, 0.5).Angle;
            bool backwards = Math.Cos(angle) < -0.000001 || (Math.Abs(Math.Cos(angle)) <= 0.000001 && Math.Sin(angle) < 0);
            bool flipIcon = backwards && icon.ResolveRotationAlignment(Camera.Zoom) == MapSymbolRotationAlignment.Map && icon.ResolveKeepUpright(Camera.Zoom);
            bool flipText = backwards && text.ResolveRotationAlignment(Camera.Zoom) == MapSymbolRotationAlignment.Map && text.ResolveKeepUpright(Camera.Zoom);
            Vector2[] reversed = flipIcon || flipText ? line.Reverse().ToArray() : line;
            int count = spacing > 0 ? (int)Math.Ceiling(length / spacing) : 1;
            for (int repeat = 0; repeat < count; repeat++)
            {
                if (accepted.Count >= _options.MaxLabels)
                {
                    return;
                }

                double distance = spacing > 0 ? Math.Min(spacing / 2, length / 2) + (repeat * (double)spacing) : length / 2;
                if (distance > length)
                {
                    continue;
                }

                (double X, double Y, double Angle) source = SourceAnchorAt(path, distance / length);
                if (!OwnsSourceAnchor(source.X, source.Y, layer.Extent, item))
                {
                    continue;
                }

                Vector2 anchor = ProjectSourceAnchor(source.X, source.Y, layer.Extent, item, placement, copy, cameraX, cameraY);
                _symbolAnchorY = anchor.Y;
                GlyphPlacement[]? iconGlyphs = LinePairGlyphs(icon, iconLayout, feature, flipIcon ? reversed : line, flipIcon ? length - distance : distance, anchor);
                GlyphPlacement[]? textGlyphs = LinePairGlyphs(text, textLayout, feature, flipText ? reversed : line, flipText ? length - distance : distance, anchor);
                RecordLinePairCandidate(canvas, paint, feature, iconGlyphs, textGlyphs, accepted, tile);
            }
        }
    }

    private GlyphPlacement[]? LinePairGlyphs(MapLabelStyle style, TextLayout2D? layout, MapTileFeature feature, Vector2[] line, double distance, Vector2 anchor)
    {
        if (layout is null || layout.Geometry.Count == 0)
        {
            return null;
        }

        float scale = style.ResolvePointScale(feature, Camera.Zoom);
        float rotation = style.ResolvePointRotation(feature, Camera.Zoom);
        Vector2 offset = style.ResolveLineOffset(feature, Camera.Zoom);
        MapSymbolRotationAlignment alignment = style.ResolveRotationAlignment(Camera.Zoom);
        bool map = alignment == MapSymbolRotationAlignment.Map;
        if (style.IsRigidLineSymbol)
        {
            float tangent = map ? PointOnLine(line, distance).Angle : 0;
            Vector2 shifted = anchor + Vector2.TransformNormal(offset * scale, Matrix3x2.CreateRotation(tangent));
            return PointGlyphs(style, layout, feature, shifted, extraRotation: tangent);
        }

        if (alignment == MapSymbolRotationAlignment.Viewport)
        {
            Vector2 shifted = anchor + Vector2.TransformNormal(offset * scale, Matrix3x2.CreateRotation(rotation * MathF.PI / 180));
            return PointGlyphs(style, layout, feature, shifted);
        }

        GlyphPlacement[]? glyphs = CurvedGlyphs(layout, line, style.Offset, distance, map && style.ResolveKeepUpright(Camera.Zoom), style.ResolveMaxAngle(Camera.Zoom), scale, offset, rotation, map);
        if (glyphs is not null && style.ResolveScreenTranslation(Camera.Zoom) is { } translation && translation != Vector2.Zero)
        {
            var transform = Matrix3x2.CreateTranslation(translation);
            for (int index = 0; index < glyphs.Length; index++)
            {
                glyphs[index] = glyphs[index] with { Transform = glyphs[index].Transform * transform };
            }
        }

        return glyphs;
    }

    private void RecordLinePairCandidate(DrawingCanvas2D canvas, MapStyleLayer paint, MapTileFeature feature, GlyphPlacement[]? iconGlyphs, GlyphPlacement[]? textGlyphs, List<LabelBox> accepted, LabelBox? tile)
    {
        MapLabelStyle icon = paint.Label!;
        MapLabelStyle text = paint.CompanionLabel!;
        LabelBox iconBounds = iconGlyphs is { Length: > 0 } ? PaddedBounds(iconGlyphs, icon, feature) : default;
        LabelBox textBounds = textGlyphs is { Length: > 0 } ? PaddedBounds(textGlyphs, text, feature) : default;
        bool iconFits = iconGlyphs is { Length: > 0 } && PairComponentFits(iconBounds, icon, feature, accepted, tile);
        bool textFits = textGlyphs is { Length: > 0 } && PairComponentFits(textBounds, text, feature, accepted, tile);
        bool iconOptional = paint.ResolveIconOptional(Camera.Zoom);
        bool textOptional = paint.ResolveTextOptional(Camera.Zoom);
        if ((!iconFits && !iconOptional) || (!textFits && !textOptional))
        {
            return;
        }

        if (iconFits && textFits && accepted.Count <= _options.MaxLabels - 2)
        {
            accepted.Add(AcceptedSymbolBounds(iconBounds, icon));
            accepted.Add(AcceptedSymbolBounds(textBounds, text));
            DrawPlacedLabel(canvas, icon, feature, iconGlyphs!);
            DrawPlacedLabel(canvas, text, feature, textGlyphs!);
        }
        else if (textFits && iconOptional && accepted.Count < _options.MaxLabels)
        {
            accepted.Add(AcceptedSymbolBounds(textBounds, text));
            DrawPlacedLabel(canvas, text, feature, textGlyphs!);
        }
        else if (iconFits && textOptional && accepted.Count < _options.MaxLabels)
        {
            accepted.Add(AcceptedSymbolBounds(iconBounds, icon));
            DrawPlacedLabel(canvas, icon, feature, iconGlyphs!);
        }
    }
}

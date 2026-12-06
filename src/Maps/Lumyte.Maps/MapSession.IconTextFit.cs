using System.Numerics;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Fits prepared icon geometry without reshaping text, loading resources or mutating snapshots.</summary>
public sealed partial class MapSession
{
    private static Matrix3x2 IconFitTransform(MapStyleLayer paint, TextLayout2D iconLayout, TextLayout2D textLayout, MapTileFeature feature, double zoom, Vector2 anchor, out int patchCount, int candidate = -1, bool rotate = true)
    {
        MapLabelStyle icon = paint.Label!;
        MapLabelStyle text = paint.CompanionLabel!;
        float iconScale = icon.ResolvePointScale(feature, zoom);
        float textScale = text.ResolvePointScale(feature, zoom);
        double intrinsicWidth = iconLayout.Bounds.Width * (double)iconScale;
        double intrinsicHeight = iconLayout.Bounds.Height * (double)iconScale;
        double textWidth = textLayout.Bounds.Width * (double)textScale;
        double textHeight = textLayout.Bounds.Height * (double)textScale;
        bool fitWidth = paint.IconTextFit is MapIconTextFit.Width or MapIconTextFit.Both;
        bool fitHeight = paint.IconTextFit is MapIconTextFit.Height or MapIconTextFit.Both;
        Vector4 pad = paint.IconTextFitPadding;
        double width = fitWidth ? textWidth + pad.W + pad.Y : intrinsicWidth;
        double height = fitHeight ? textHeight + pad.X + pad.Z : intrinsicHeight;
        double contentX = 0;
        double contentY = 0;
        if (iconLayout.Geometry.Count == 1 && icon.TryGetRasterSprite(iconLayout.Geometry[0], out MapPreparedSprite? raster))
        {
            MapLibreSpriteEntry entry = raster!.Entry;
            if (fitWidth)
            {
                (width, contentX) = ContentFitAxis(iconLayout.Bounds.Width, entry.Content.X / entry.PixelRatio, (entry.Content.X + entry.Content.Width) / entry.PixelRatio, width, iconScale, entry.PixelRatio, entry.StretchX);
            }

            if (fitHeight)
            {
                (height, contentY) = ContentFitAxis(iconLayout.Bounds.Height, entry.Content.Y / entry.PixelRatio, (entry.Content.Y + entry.Content.Height) / entry.PixelRatio, height, iconScale, entry.PixelRatio, entry.StretchY);
            }
        }

        if (iconLayout.Bounds.Width <= 0 || iconLayout.Bounds.Height <= 0 ||
            !double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0 || width > 65536 || height > 65536)
        {
            throw new InvalidOperationException("Fitted icon dimensions must be positive and at most65536 logical pixels.");
        }

        Vector2 textOffset = candidate < 0 ? text.PointOffset(textLayout, feature, zoom) : text.VariablePointOffset(textLayout, feature, zoom, candidate);
        double textLeft = anchor.X + ((textLayout.Bounds.X + (double)textOffset.X) * textScale);
        double textTop = anchor.Y + ((textLayout.Bounds.Y + (double)textOffset.Y) * textScale);
        double left = fitWidth ? textLeft - pad.W - contentX : textLeft + (textWidth / 2) - (width / 2);
        double top = fitHeight ? textTop - pad.X - contentY : textTop + (textHeight / 2) - (height / 2);
        Matrix3x2 result = Matrix3x2.CreateTranslation(-iconLayout.Bounds.X, -iconLayout.Bounds.Y)
            * Matrix3x2.CreateScale((float)(width / iconLayout.Bounds.Width), (float)(height / iconLayout.Bounds.Height))
            * Matrix3x2.CreateTranslation((float)left, (float)top)
            * Matrix3x2.CreateTranslation((icon.ResolvePointOffset(feature, zoom) * iconScale) + icon.ResolveScreenTranslation(zoom));
        if (!float.IsFinite(result.M11) || !float.IsFinite(result.M22) || result.M11 <= 0 || result.M22 <= 0 || !float.IsFinite(result.M31) || !float.IsFinite(result.M32))
        {
            throw new InvalidOperationException("Icon fitting exceeds finite transform capacity.");
        }

        patchCount = 1;
        if (StretchSprite(icon, iconLayout) is { } sprite)
        {
            FitSlice[] horizontal = FitSlices(iconLayout.Bounds.Width, (double)result.M11 * iconLayout.Bounds.Width, iconScale, sprite.Entry.PixelRatio, sprite.Entry.StretchX);
            FitSlice[] vertical = FitSlices(iconLayout.Bounds.Height, (double)result.M22 * iconLayout.Bounds.Height, iconScale, sprite.Entry.PixelRatio, sprite.Entry.StretchY);
            patchCount = checked(horizontal.Length * vertical.Length);
            if (patchCount > 1024)
            {
                throw new InvalidOperationException("Fitted sprite slice capacity exceeds1024 patches per candidate.");
            }
        }

        float rotation = icon.ResolvePointRotation(feature, zoom);
        if (rotate && rotation != 0)
        {
            Vector2 center = anchor + icon.ResolveScreenTranslation(zoom);
            result *= Matrix3x2.CreateTranslation(-center) * Matrix3x2.CreateRotation(rotation * MathF.PI / 180) * Matrix3x2.CreateTranslation(center);
            if (!float.IsFinite(result.M11) || !float.IsFinite(result.M12) || !float.IsFinite(result.M21) || !float.IsFinite(result.M22) ||
                !float.IsFinite(result.M31) || !float.IsFinite(result.M32))
            {
                throw new InvalidOperationException("Rotated fitted icon exceeds finite transform capacity.");
            }
        }

        return result;
    }

    private GlyphPlacement[] FittedIconGlyphs(MapStyleLayer paint, TextLayout2D icon, TextLayout2D text, MapTileFeature feature, Vector2 anchor, int candidate = -1)
    {
        MapPreparedSprite? sprite = StretchSprite(paint.Label!, icon);
        Matrix3x2 transform = IconFitTransform(paint, icon, text, feature, Camera.Zoom, anchor, out _, candidate, rotate: sprite is null);
        if (sprite is null)
        {
            return icon.Geometry.Select(geometry => new GlyphPlacement(geometry, transform)).ToArray();
        }

        Vector2 center = anchor + paint.Label!.ResolveScreenTranslation(Camera.Zoom);
        Matrix3x2 frame = Matrix3x2.CreateTranslation(-center)
            * Matrix3x2.CreateRotation(paint.Label.ResolvePointRotation(feature, Camera.Zoom) * MathF.PI / 180)
            * Matrix3x2.CreateTranslation(center);
        return NinePatchGlyphs(icon, sprite, transform, paint.Label.ResolvePointScale(feature, Camera.Zoom), frame);
    }
}

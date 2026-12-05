using System.Numerics;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Bounded source-interval slicing; atlas resources remain borrowed and immutable.</summary>
public sealed partial class MapSession
{
    private static FitSlice[] FitSlices(float extent, double target, float scale, float ratio, IReadOnlyList<MapLibreSpriteStretch> stretches)
    {
        if (stretches.Count == 0)
        {
            return [new(0, extent, 0, (float)target)];
        }

        if (stretches.Count != 1)
        {
            throw new NotSupportedException("Fitted sprites currently support one stretch interval per axis.");
        }

        float start = stretches[0].Start / ratio;
        float end = stretches[0].End / ratio;
        double leading = start * (double)scale;
        double trailing = (extent - (double)end) * scale;
        double center = target - leading - trailing;
        if (!double.IsFinite(center) || center <= 0 || (float)center <= 0)
        {
            throw new InvalidOperationException("Fitted sprite dimensions must exceed their fixed scaled borders.");
        }

        var slices = new List<FitSlice>(3);
        if (start > 0)
        {
            slices.Add(new(0, start, 0, (float)leading));
        }

        slices.Add(new(start, end - start, (float)leading, (float)center));
        if (end < extent)
        {
            slices.Add(new(end, extent - end, (float)(leading + center), (float)trailing));
        }

        foreach (FitSlice slice in slices)
        {
            float factor = slice.DestinationLength / slice.SourceLength;
            if (!float.IsFinite(factor) || factor <= 0)
            {
                throw new InvalidOperationException("Fitted stretch slice transform must remain positive and finite.");
            }
        }

        return slices.ToArray();
    }

    private static MapPreparedSprite? StretchSprite(MapLabelStyle style, TextLayout2D layout)
        => layout.Geometry.Count == 1 && style.TryGetRasterSprite(layout.Geometry[0], out MapPreparedSprite? sprite) &&
            (sprite!.Entry.StretchX.Count > 0 || sprite.Entry.StretchY.Count > 0) ? sprite : null;

    private static GlyphPlacement[] NinePatchGlyphs(TextLayout2D layout, MapPreparedSprite sprite, Matrix3x2 fitted, float scale)
    {
        FitSlice[] horizontal = FitSlices(layout.Bounds.Width, (double)fitted.M11 * layout.Bounds.Width, scale, sprite.Entry.PixelRatio, sprite.Entry.StretchX);
        FitSlice[] vertical = FitSlices(layout.Bounds.Height, (double)fitted.M22 * layout.Bounds.Height, scale, sprite.Entry.PixelRatio, sprite.Entry.StretchY);
        var placements = new GlyphPlacement[horizontal.Length * vertical.Length];
        int index = 0;
        foreach (FitSlice y in vertical)
        {
            foreach (FitSlice x in horizontal)
            {
                float sx = x.DestinationLength / x.SourceLength;
                float sy = y.DestinationLength / y.SourceLength;
                Matrix3x2 transform = Matrix3x2.CreateScale(sx, sy) * Matrix3x2.CreateTranslation(fitted.M31 + x.DestinationStart - (x.SourceStart * sx), fitted.M32 + y.DestinationStart - (y.SourceStart * sy));
                placements[index++] = new(layout.Geometry[0], transform) { SourceClip = new(x.SourceStart, y.SourceStart, x.SourceLength, y.SourceLength) };
            }
        }

        return placements;
    }

    private readonly record struct FitSlice(float SourceStart, float SourceLength, float DestinationStart, float DestinationLength);
}

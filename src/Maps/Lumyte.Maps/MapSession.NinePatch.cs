using System.Numerics;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Bounded source-interval slicing; atlas resources remain borrowed and immutable.</summary>
public sealed partial class MapSession
{
    private static (double Extent, double Prefix) ContentFitAxis(float extent, float start, float end, double desired, float scale, float ratio, IReadOnlyList<MapLibreSpriteStretch> stretches)
    {
        double length = end - (double)start;
        if (stretches.Count == 0)
        {
            double factor = desired / length;
            return (extent * factor, start * factor);
        }

        double total = 0;
        double inside = 0;
        double prefix = 0;
        foreach (MapLibreSpriteStretch interval in stretches)
        {
            double a = interval.Start / ratio;
            double b = interval.End / ratio;
            total += b - a;
            inside += Math.Max(0, Math.Min(b, end) - Math.Max(a, start));
            prefix += Math.Max(0, Math.Min(b, start) - a);
        }

        double fixedContent = length - inside;
        double factorInContent = inside > 0 ? (desired - (fixedContent * scale)) / inside : scale;
        if (!double.IsFinite(factorInContent) || factorInContent <= 0 || (inside == 0 && desired != length * (double)scale))
        {
            throw new InvalidOperationException("Sprite content cannot fit the requested size within its declared stretch regions.");
        }

        return (((extent - total) * scale) + (total * factorInContent), ((start - prefix) * scale) + (prefix * factorInContent));
    }

    private static FitSlice[] FitSlices(float extent, double target, float scale, float ratio, IReadOnlyList<MapLibreSpriteStretch> stretches)
    {
        if (stretches.Count == 0)
        {
            return [new(0, extent, 0, (float)target)];
        }

        double stretchedSource = 0;
        foreach (MapLibreSpriteStretch interval in stretches)
        {
            stretchedSource += (interval.End / ratio) - (double)(interval.Start / ratio);
        }

        double fixedSource = extent - stretchedSource;
        double remaining = target - (fixedSource * scale);
        if (!double.IsFinite(remaining) || remaining <= 0 || stretchedSource <= 0)
        {
            throw new InvalidOperationException("Fitted sprite dimensions must exceed their fixed scaled regions.");
        }

        var slices = new List<FitSlice>((stretches.Count * 2) + 1);
        double destination = 0;
        float source = 0;
        void Append(float sourceEnd, bool stretch)
        {
            if (sourceEnd == source)
            {
                return;
            }

            double next = sourceEnd == extent ? target : destination + ((sourceEnd - (double)source) * (stretch ? remaining / stretchedSource : scale));
            var slice = new FitSlice(source, sourceEnd, (float)destination, (float)next);
            float factor = slice.DestinationLength / slice.SourceLength;
            if (!float.IsFinite(factor) || factor <= 0)
            {
                throw new InvalidOperationException("Fitted stretch slice transform must remain positive and finite.");
            }

            slices.Add(slice);
            destination = next;
            source = sourceEnd;
        }

        foreach (MapLibreSpriteStretch interval in stretches)
        {
            Append(interval.Start / ratio, false);
            Append(interval.End / ratio, true);
        }

        Append(extent, false);
        return slices.ToArray();
    }

    private static MapPreparedSprite? StretchSprite(MapLabelStyle style, TextLayout2D layout)
        => layout.Geometry.Count == 1 && style.TryGetRasterSprite(layout.Geometry[0], out MapPreparedSprite? sprite) &&
            (sprite!.Entry.StretchX.Count > 0 || sprite.Entry.StretchY.Count > 0) ? sprite : null;

    private static GlyphPlacement[] NinePatchGlyphs(TextLayout2D layout, MapPreparedSprite sprite, Matrix3x2 fitted, float scale, Matrix3x2 frame)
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
                placements[index++] = new(layout.Geometry[0], transform)
                {
                    OwnershipFrame = frame,
                    OwnershipClip = new(fitted.M31 + x.DestinationStart, fitted.M32 + y.DestinationStart, fitted.M31 + x.DestinationEnd, fitted.M32 + y.DestinationEnd),
                };
            }
        }

        return placements;
    }

    private readonly record struct FitSlice(float SourceStart, float SourceEnd, float DestinationStart, float DestinationEnd)
    {
        public float SourceLength => SourceEnd - SourceStart;

        public float DestinationLength => DestinationEnd - DestinationStart;
    }
}

using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps;

/// <summary>Immutable raster sprite borrowing its image/view/sampler/allocation through every consuming GPU completion.</summary>
/// <remarks>Map/style/session disposal never releases borrowed graphics resources. The application retains their owner.</remarks>
public sealed class MapPreparedSprite
{
    /// <summary>Initializes a new instance of the <see cref="MapPreparedSprite"/> class outside recording.</summary>
    /// <param name="image">Borrowed sampled color atlas.</param>
    /// <param name="entry">Validated metadata for a non-SDF sprite inside the atlas view.</param>
    public MapPreparedSprite(Image2D image, MapLibreSpriteEntry entry)
        : this(image, entry, null)
    {
    }

    private MapPreparedSprite(Image2D image, MapLibreSpriteEntry entry, MapSpriteSdfEncoding? encoding)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.IsSdf != (encoding is not null))
        {
            throw new NotSupportedException("SDF metadata requires an explicit encoding; color images cannot be reinterpreted as SDF.");
        }

        if (!float.IsFinite(entry.LogicalWidth) || !float.IsFinite(entry.LogicalHeight)
            || entry.LogicalWidth <= 0 || entry.LogicalHeight <= 0 || entry.LogicalWidth > 16384 || entry.LogicalHeight > 16384)
        {
            throw new ArgumentException("Raster sprite logical dimensions exceed capacity.");
        }

        if (encoding is not null && encoding.HaloPadding > Math.Min(entry.Region.Width, entry.Region.Height) / 2)
        {
            throw new ArgumentException("Declared SDF halo padding exceeds the sprite dimensions.", nameof(encoding));
        }

        // Validate image source and view before a session can begin writing commands.
        var pattern = new ImagePattern2D
        {
            View = image.View,
            Source = entry.Region,
            Alpha = image.Alpha,
            PatternToLocal = Matrix3x2.CreateScale(1 / entry.PixelRatio),
            TileX = ImageTileMode2D.Decal,
            TileY = ImageTileMode2D.Decal,
            Filter = image.Sampler.Desc.MagFilter == FilterMode.Nearest ? ImageFilter2D.Nearest : ImageFilter2D.Linear,
        };
        FitContentExpansion = Math.Max(ContentExpansion(entry.Region.Width, entry.Content.X, entry.Content.Width, entry.StretchX), ContentExpansion(entry.Region.Height, entry.Content.Y, entry.Content.Height, entry.StretchY));
        SdfEncoding = encoding;
        SdfPattern = encoding is null ? null : pattern;
        OpacityPaint = encoding is null ? PaintGraph2D.ImagePattern(pattern)
            : PaintGraph2D.DistanceField(pattern, encoding.DistanceRange, PaintGraph2D.Solid(new(1, 1, 1, 1)), DistanceFieldMode2D.Alpha, encoding.Contour);
        OpacitySamplingSupported = encoding is not null || (image.Sampler.Desc.MinFilter == image.Sampler.Desc.MagFilter && image.Sampler.Desc.MaxAnisotropy == 1);
        Image = image;
        Entry = entry;
    }

    /// <summary>Gets the borrowed atlas image, retained externally through final GPU completion.</summary>
    public Image2D Image { get; }

    /// <summary>Gets immutable atlas metadata.</summary>
    public MapLibreSpriteEntry Entry { get; }

    /// <summary>Gets the explicit alpha-distance interpretation, or null for a color image.</summary>
    public MapSpriteSdfEncoding? SdfEncoding { get; }

    internal double FitContentExpansion { get; }

    internal PaintGraph2D OpacityPaint { get; }

    internal bool OpacitySamplingSupported { get; }

    private ImagePattern2D? SdfPattern { get; }

    /// <summary>Prepares a borrowed alpha SDF using raw linear storage and explicitly declared encoder parameters.</summary>
    /// <param name="image">Borrowed linear RGBA8/RGBA16 atlas. Field reconstruction uses linear filtering, not its color sampler.</param>
    /// <param name="entry">Metadata explicitly marked sdf.</param>
    /// <param name="encoding">Application-verified encoder range and contour; no guessing from the sdf boolean.</param>
    /// <returns>An immutable field descriptor borrowing graphics resources through GPU completion.</returns>
    public static MapPreparedSprite CreateSdf(Image2D image, MapLibreSpriteEntry entry, MapSpriteSdfEncoding encoding)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        return new(image, entry, encoding);
    }

    internal PaintGraph2D SdfPaint(PaintGraph2D ink, float localRadius = 0, float localBlur = 0)
    {
        float contour = SdfHaloContour(localRadius, localBlur);
        return PaintGraph2D.DistanceField(SdfPattern!, SdfEncoding!.DistanceRange, ink, DistanceFieldMode2D.Alpha, contour, localBlur * Entry.PixelRatio / 2);
    }

    internal float SdfHaloContour(float localRadius, float localBlur = 0)
    {
        if (SdfEncoding is not { } encoding)
        {
            throw new InvalidOperationException("Color sprite has no signed-distance encoding.");
        }

        float sourceRadius = (localRadius + (localBlur / 2)) * Entry.PixelRatio;
        float fullExpansion = (localRadius + localBlur) * Entry.PixelRatio;
        float contour = encoding.Contour - (sourceRadius / encoding.DistanceRange);
        if (!float.IsFinite(sourceRadius) || sourceRadius < 0 || !float.IsFinite(localBlur) || localBlur < 0 || !float.IsFinite(fullExpansion) || fullExpansion > encoding.HaloPadding || !float.IsFinite(contour) || contour <= 0)
        {
            throw new InvalidOperationException("SDF halo exceeds declared encoded-distance/padding capacity.");
        }

        return contour;
    }

    private static double ContentExpansion(float extent, float start, float length, IReadOnlyList<MapLibreSpriteStretch> stretches)
    {
        if (stretches.Count == 0)
        {
            return extent / (double)length;
        }

        double total = 0;
        double inside = 0;
        foreach (MapLibreSpriteStretch interval in stretches)
        {
            total += interval.End - interval.Start;
            inside += Math.Max(0, Math.Min(interval.End, (double)start + length) - Math.Max(interval.Start, start));
        }

        return inside > 0 ? Math.Max(1, total / inside) : 1;
    }
}

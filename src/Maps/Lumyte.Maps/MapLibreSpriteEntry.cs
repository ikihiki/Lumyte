using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps;

/// <summary>Copied sprite geometry and layout metadata; no borrowed graphics resource is retained.</summary>
public sealed class MapLibreSpriteEntry
{
    internal MapLibreSpriteEntry(Rect2D region, float pixelRatio, bool sdf, Rect2D content, IReadOnlyList<MapLibreSpriteStretch> stretchX, IReadOnlyList<MapLibreSpriteStretch> stretchY)
    {
        Region = region;
        PixelRatio = pixelRatio;
        IsSdf = sdf;
        Content = content;
        StretchX = stretchX;
        StretchY = stretchY;
    }

    /// <summary>Gets the atlas texel rectangle.</summary>
    public Rect2D Region { get; }

    /// <summary>Gets texels per logical pixel.</summary>
    public float PixelRatio { get; }

    /// <summary>Gets a value indicating whether the sprite declares single-channel SDF, not an MSDF rendering promise.</summary>
    public bool IsSdf { get; }

    /// <summary>Gets source-relative content rectangle in texels.</summary>
    public Rect2D Content { get; }

    /// <summary>Gets immutable horizontal stretch intervals.</summary>
    public IReadOnlyList<MapLibreSpriteStretch> StretchX { get; }

    /// <summary>Gets immutable vertical stretch intervals.</summary>
    public IReadOnlyList<MapLibreSpriteStretch> StretchY { get; }

    /// <summary>Gets logical-pixel icon width.</summary>
    public float LogicalWidth => Region.Width / PixelRatio;

    /// <summary>Gets logical-pixel icon height.</summary>
    public float LogicalHeight => Region.Height / PixelRatio;
}

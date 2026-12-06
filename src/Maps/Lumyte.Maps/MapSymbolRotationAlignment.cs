namespace Lumyte.Maps;

/// <summary>Prepared symbol orientation in the current rotation-free, zero-pitch map camera.</summary>
public enum MapSymbolRotationAlignment
{
    /// <summary>Map-aligned for along-line labels, viewport-aligned otherwise.</summary>
    Auto,

    /// <summary>Follow line tangents when placed along a line.</summary>
    Map,

    /// <summary>Keep the whole label in viewport orientation at each source anchor.</summary>
    Viewport,

    /// <summary>Keep individual glyph axes in viewport orientation while their centers follow the line.</summary>
    ViewportGlyph,
}

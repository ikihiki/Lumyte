namespace Lumyte.Maps;

/// <summary>Placement strategy for already shaped text and vector symbols.</summary>
public enum MapLabelPlacement
{
    /// <summary>One label per source point.</summary>
    Point,

    /// <summary>Horizontal text centered on the arc-length midpoint of each line.</summary>
    LineCenter,

    /// <summary>Horizontal text on an interior scanline anchor, respecting holes.</summary>
    PolygonInterior,

    /// <summary>Glyph outlines follow the line with a bounded bend between glyphs.</summary>
    AlongLine,
}

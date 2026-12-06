using System.Numerics;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps;

/// <summary>One externally positioned nonblank glyph borrowing an explicitly encoded SDF sprite.</summary>
/// <param name="Sprite">Borrowed field resources, pinned externally through every consuming submission.</param>
/// <param name="Origin">Full padded bitmap's top-left in logical run coordinates, not an implicit baseline or advance.</param>
/// <param name="InkBounds">Optional caller-verified conservative ink bounds in run coordinates; null uses the full padded quad.</param>
public readonly record struct MapPreparedGlyphPlacement(MapPreparedSprite Sprite, Vector2 Origin, Rect2D? InkBounds)
{
    /// <summary>Initializes a new instance of the <see cref="MapPreparedGlyphPlacement"/> struct using full-quad placement bounds.</summary>
    /// <param name="sprite">Borrowed verified field.</param>
    /// <param name="origin">Full padded bitmap origin.</param>
    public MapPreparedGlyphPlacement(MapPreparedSprite sprite, Vector2 origin)
        : this(sprite, origin, null)
    {
    }

    /// <summary>Deconstructs the original two-component placement contract.</summary>
    /// <param name="sprite">Borrowed field.</param>
    /// <param name="origin">Full padded bitmap origin.</param>
    public void Deconstruct(out MapPreparedSprite sprite, out Vector2 origin)
    {
        sprite = Sprite;
        origin = Origin;
    }
}

using System.Numerics;

namespace Lumyte.Maps;

/// <summary>One externally positioned nonblank glyph borrowing an explicitly encoded SDF sprite.</summary>
/// <param name="Sprite">Borrowed field resources, pinned externally through every consuming submission.</param>
/// <param name="Origin">Full padded bitmap's top-left in logical run coordinates, not an implicit baseline or advance.</param>
public readonly record struct MapPreparedGlyphPlacement(MapPreparedSprite Sprite, Vector2 Origin);

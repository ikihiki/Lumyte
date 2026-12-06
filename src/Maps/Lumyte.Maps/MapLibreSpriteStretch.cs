namespace Lumyte.Maps;

/// <summary>A source-relative half-open stretch interval in texels.</summary>
/// <param name="Start">Inclusive start.</param>
/// <param name="End">Exclusive end.</param>
public readonly record struct MapLibreSpriteStretch(int Start, int End);

using System.Numerics;

namespace Lumyte.UI.Charts;

/// <summary>A clipped line in normalized plot coordinates, with Y increasing downward.</summary>
/// <param name="Start">The start in the unit plot rectangle.</param>
/// <param name="End">The end in the unit plot rectangle.</param>
public readonly record struct ChartSegment(Vector2 Start, Vector2 End);

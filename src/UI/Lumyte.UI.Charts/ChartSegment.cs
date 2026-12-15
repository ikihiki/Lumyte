using System.Numerics;

namespace Lumyte.UI.Charts;

/// <summary>A clipped local line with Y increasing downward; LineChartGeometry.Build returns normalized coordinates.</summary>
/// <param name="Start">The start in local coordinates.</param>
/// <param name="End">The end in local coordinates.</param>
public readonly record struct ChartSegment(Vector2 Start, Vector2 End);

namespace Lumyte.UI.Charts;

/// <summary>A Cartesian point; null Y explicitly breaks the line rather than implying zero.</summary>
/// <param name="X">The finite horizontal coordinate, in application-defined units.</param>
/// <param name="Y">The finite vertical coordinate or missing observation.</param>
public readonly record struct ChartPoint(double X, double? Y);

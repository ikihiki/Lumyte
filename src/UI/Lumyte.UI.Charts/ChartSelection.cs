namespace Lumyte.UI.Charts;

/// <summary>An immutable observed data point selected for inspection; never an interpolated line value.</summary>
/// <param name="SeriesKey">The stable series key.</param>
/// <param name="SeriesName">The displayed series name.</param>
/// <param name="PointIndex">The original observation index.</param>
/// <param name="X">The data X coordinate.</param>
/// <param name="Y">The finite data Y coordinate.</param>
public sealed record ChartSelection(string SeriesKey, string SeriesName, int PointIndex, double X, double Y);

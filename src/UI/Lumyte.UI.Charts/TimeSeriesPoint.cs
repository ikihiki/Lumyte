namespace Lumyte.UI.Charts;

/// <summary>A timestamped value; null explicitly breaks the line rather than implying zero.</summary>
/// <param name="Time">The instant, compared in UTC.</param>
/// <param name="Value">The finite value or missing observation.</param>
public readonly record struct TimeSeriesPoint(DateTimeOffset Time, double? Value);

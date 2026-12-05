namespace Lumyte.UI.Charts;

/// <summary>Explicit shared time and value bounds; no wall clock, timezone or automatic range mutation.</summary>
public sealed record TimeSeriesViewport
{
    /// <summary>Initializes a new instance of the <see cref="TimeSeriesViewport"/> class.</summary>
    /// <param name="start">The inclusive start instant.</param>
    /// <param name="end">The inclusive end instant, strictly after start.</param>
    /// <param name="minimum">The finite lower value bound.</param>
    /// <param name="maximum">The finite upper bound with a positive finite span.</param>
    public TimeSeriesViewport(DateTimeOffset start, DateTimeOffset end, double minimum, double maximum)
    {
        if (end <= start)
        {
            throw new ArgumentOutOfRangeException(nameof(end));
        }

        if (!double.IsFinite(minimum) || !double.IsFinite(maximum) || maximum <= minimum || !double.IsFinite(maximum - minimum))
        {
            throw new ArgumentOutOfRangeException(nameof(maximum));
        }

        Start = start;
        End = end;
        Minimum = minimum;
        Maximum = maximum;
    }

    /// <summary>Gets the start instant.</summary>
    public DateTimeOffset Start { get; }

    /// <summary>Gets the end instant.</summary>
    public DateTimeOffset End { get; }

    /// <summary>Gets the minimum value.</summary>
    public double Minimum { get; }

    /// <summary>Gets the maximum value.</summary>
    public double Maximum { get; }
}

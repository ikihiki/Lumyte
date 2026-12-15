namespace Lumyte.UI.Charts;

/// <summary>Independent explicit X/Y bounds in application-defined units, without date or clock semantics.</summary>
public sealed record ChartViewport
{
    /// <summary>Initializes a new instance of the <see cref="ChartViewport"/> class.</summary>
    /// <param name="minimumX">The finite lower X bound.</param>
    /// <param name="maximumX">The finite upper X bound with a positive finite span.</param>
    /// <param name="minimumY">The finite lower Y bound.</param>
    /// <param name="maximumY">The finite upper Y bound with a positive finite span.</param>
    public ChartViewport(double minimumX, double maximumX, double minimumY, double maximumY)
    {
        ValidateRange(minimumX, maximumX, nameof(maximumX));
        ValidateRange(minimumY, maximumY, nameof(maximumY));
        MinimumX = minimumX;
        MaximumX = maximumX;
        MinimumY = minimumY;
        MaximumY = maximumY;
    }

    /// <summary>Gets the minimum X coordinate.</summary>
    public double MinimumX { get; }

    /// <summary>Gets the maximum X coordinate.</summary>
    public double MaximumX { get; }

    /// <summary>Gets the minimum Y coordinate.</summary>
    public double MinimumY { get; }

    /// <summary>Gets the maximum Y coordinate.</summary>
    public double MaximumY { get; }

    private static void ValidateRange(double minimum, double maximum, string parameter)
    {
        if (!double.IsFinite(minimum) || !double.IsFinite(maximum) || maximum <= minimum || !double.IsFinite(maximum - minimum))
        {
            throw new ArgumentOutOfRangeException(parameter);
        }
    }
}

using Lumyte.Mathematics.Colors;

namespace Lumyte.UI.Charts;

/// <summary>An immutable copied series, independent of a mounted chart and its producer.</summary>
public sealed class TimeSeries
{
    /// <summary>Initializes a new instance of the <see cref="TimeSeries"/> class.</summary>
    /// <param name="key">The nonempty stable series key.</param>
    /// <param name="name">The explicit display name.</param>
    /// <param name="points">Strictly increasing instants, with null gaps.</param>
    /// <param name="color">The explicit unit sRGB color.</param>
    public TimeSeries(string key, string name, IEnumerable<TimeSeriesPoint> points, SRgba<float> color)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(points);
        if (!float.IsFinite(color.R) || !float.IsFinite(color.G) || !float.IsFinite(color.B) || !float.IsFinite(color.A)
            || color.R < 0 || color.R > 1 || color.G < 0 || color.G > 1 || color.B < 0 || color.B > 1 || color.A < 0 || color.A > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(color));
        }

        TimeSeriesPoint[] copy = points.ToArray();
        for (int i = 0; i < copy.Length; i++)
        {
            if ((copy[i].Value is double value && !double.IsFinite(value)) || (i > 0 && copy[i].Time <= copy[i - 1].Time))
            {
                throw new ArgumentException("Values must be finite and instants strictly increasing.", nameof(points));
            }
        }

        Key = key;
        Name = name;
        Points = Array.AsReadOnly(copy);
        Color = color;
    }

    /// <summary>Gets the stable key.</summary>
    public string Key { get; }

    /// <summary>Gets the display name.</summary>
    public string Name { get; }

    /// <summary>Gets the immutable observations.</summary>
    public IReadOnlyList<TimeSeriesPoint> Points { get; }

    /// <summary>Gets the series color.</summary>
    public SRgba<float> Color { get; }
}

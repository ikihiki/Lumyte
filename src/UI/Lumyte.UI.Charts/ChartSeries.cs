using Lumyte.Mathematics.Colors;

namespace Lumyte.UI.Charts;

/// <summary>An immutable copied series, independent of a mounted chart and its producer.</summary>
public sealed class ChartSeries
{
    /// <summary>Initializes a new instance of the <see cref="ChartSeries"/> class.</summary>
    /// <param name="key">The nonempty stable series key.</param>
    /// <param name="name">The explicit display name.</param>
    /// <param name="points">Ordered X/Y points, with null Y gaps.</param>
    /// <param name="color">The explicit unit sRGB color.</param>
    public ChartSeries(string key, string name, IEnumerable<ChartPoint> points, SRgba<float> color)
        : this(key, name, points, color, virtualize: false)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ChartSeries"/> class with optional indexed drawing.</summary>
    /// <param name="key">The stable series key.</param>
    /// <param name="name">The explicit display name.</param>
    /// <param name="points">Finite observations; virtualized series require nondecreasing X.</param>
    /// <param name="color">The explicit unit sRGB color.</param>
    /// <param name="virtualize">Whether to build a range index and use the shared virtual-scroll data cache for line drawing.</param>
    public ChartSeries(string key, string name, IEnumerable<ChartPoint> points, SRgba<float> color, bool virtualize)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(points);
        if (!float.IsFinite(color.R) || !float.IsFinite(color.G) || !float.IsFinite(color.B) || !float.IsFinite(color.A)
            || color.R < 0 || color.R > 1 || color.G < 0 || color.G > 1 || color.B < 0 || color.B > 1 || color.A < 0 || color.A > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(color));
        }

        ChartPoint[] copy = points.ToArray();
        for (int i = 0; i < copy.Length; i++)
        {
            if (!double.IsFinite(copy[i].X) || (copy[i].Y is double value && !double.IsFinite(value)))
            {
                throw new ArgumentException("X must be finite; Y must be finite or null.", nameof(points));
            }
        }

        Key = key;
        Name = name;
        Points = Array.AsReadOnly(copy);
        Color = color;
        Index = virtualize ? new ChartPointIndex(Points) : null;
    }

    /// <summary>Gets a value indicating whether the series has an index for virtualized line drawing.</summary>
    public bool IsVirtualized => Index is not null;

    /// <summary>Gets the stable key.</summary>
    public string Key { get; }

    /// <summary>Gets the display name.</summary>
    public string Name { get; }

    /// <summary>Gets the immutable observations.</summary>
    public IReadOnlyList<ChartPoint> Points { get; }

    /// <summary>Gets the series color.</summary>
    public SRgba<float> Color { get; }

    internal ChartPointIndex? Index { get; }
}

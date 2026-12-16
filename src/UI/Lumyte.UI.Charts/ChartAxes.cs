using System.Globalization;
using Lumyte.UI.Media;

namespace Lumyte.UI.Charts;

/// <summary>Immutable linear tick and label settings using a caller-owned text provider.</summary>
public sealed class ChartAxes
{
    /// <summary>Initializes a new instance of the <see cref="ChartAxes"/> class.</summary>
    /// <param name="labels">The borrowed text layout provider.</param>
    /// <param name="intervals">The preferred number of intervals on each axis, from one to twenty.</param>
    /// <param name="formatX">The X label formatter; defaults to invariant numeric formatting.</param>
    /// <param name="formatY">The Y label formatter; defaults to invariant numeric formatting.</param>
    /// <param name="automaticTicks">Whether to choose readable 1, 2 and 5 interval sizes.</param>
    public ChartAxes(ITextLayoutProvider labels, int intervals = 4, Func<double, string>? formatX = null, Func<double, string>? formatY = null, bool automaticTicks = true)
    {
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentOutOfRangeException.ThrowIfLessThan(intervals, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(intervals, 20);
        Labels = labels;
        Intervals = intervals;
        AutomaticTicks = automaticTicks;
        FormatX = formatX ?? Format;
        FormatY = formatY ?? Format;
    }

    /// <summary>Gets the borrowed provider for independent text snapshots.</summary>
    public ITextLayoutProvider Labels { get; }

    /// <summary>Gets the preferred number of linear intervals on each axis.</summary>
    public int Intervals { get; }

    /// <summary>Gets a value indicating whether readable tick intervals are selected automatically.</summary>
    public bool AutomaticTicks { get; }

    /// <summary>Gets the application-defined X formatter.</summary>
    public Func<double, string> FormatX { get; }

    /// <summary>Gets the application-defined Y formatter.</summary>
    public Func<double, string> FormatY { get; }

    private static string Format(double value) => value.ToString("G4", CultureInfo.InvariantCulture);
}

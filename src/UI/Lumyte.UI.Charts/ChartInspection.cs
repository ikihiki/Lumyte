using System.Globalization;
using Lumyte.UI.Media;

namespace Lumyte.UI.Charts;

/// <summary>Enables noncapturing point inspection, crosshair and keyboard observation navigation.</summary>
public sealed class ChartInspection
{
    /// <summary>Initializes a new instance of the <see cref="ChartInspection"/> class.</summary>
    /// <param name="labels">The borrowed tooltip text provider.</param>
    /// <param name="hitRadius">The positive finite logical distance for pointer selection.</param>
    /// <param name="format">The selected-point formatter.</param>
    public ChartInspection(ITextLayoutProvider labels, float hitRadius = 12, Func<ChartSelection, string>? format = null)
    {
        ArgumentNullException.ThrowIfNull(labels);
        if (!float.IsFinite(hitRadius) || hitRadius <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(hitRadius));
        }

        Labels = labels;
        HitRadius = hitRadius;
        Format = format ?? (point => string.Create(CultureInfo.InvariantCulture, $"{point.SeriesName}: X={point.X:G6}, Y={point.Y:G6}"));
    }

    /// <summary>Gets the borrowed text provider.</summary>
    public ITextLayoutProvider Labels { get; }

    /// <summary>Gets the pointer hit distance in logical units.</summary>
    public float HitRadius { get; }

    /// <summary>Gets the selected observation formatter.</summary>
    public Func<ChartSelection, string> Format { get; }
}

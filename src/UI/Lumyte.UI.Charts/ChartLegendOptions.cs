using Lumyte.UI.Media;

namespace Lumyte.UI.Charts;

/// <summary>Enables a concrete chart's legend using a caller-owned text provider.</summary>
public sealed class ChartLegendOptions
{
    /// <summary>Initializes a new instance of the <see cref="ChartLegendOptions"/> class.</summary>
    /// <param name="labels">The borrowed provider for series names.</param>
    public ChartLegendOptions(ITextLayoutProvider labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        Labels = labels;
    }

    /// <summary>Gets the borrowed provider for independent label snapshots.</summary>
    public ITextLayoutProvider Labels { get; }
}

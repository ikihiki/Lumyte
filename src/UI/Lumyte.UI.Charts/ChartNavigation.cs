namespace Lumyte.UI.Charts;

/// <summary>Opt-in mouse drag pan and pointer-anchored wheel zoom settings.</summary>
public sealed record ChartNavigation
{
    /// <summary>Initializes a new instance of the <see cref="ChartNavigation"/> class.</summary>
    /// <param name="panAxes">Axes moved by mouse dragging.</param>
    /// <param name="zoomAxes">Axes zoomed by wheel input.</param>
    /// <param name="zoomSensitivity">Positive finite exponential scale per logical wheel pixel.</param>
    public ChartNavigation(ChartNavigationAxes panAxes = ChartNavigationAxes.Both, ChartNavigationAxes zoomAxes = ChartNavigationAxes.Both, double zoomSensitivity = 0.0025)
    {
        if ((panAxes & ~ChartNavigationAxes.Both) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(panAxes));
        }

        if ((zoomAxes & ~ChartNavigationAxes.Both) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(zoomAxes));
        }

        if (!double.IsFinite(zoomSensitivity) || zoomSensitivity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(zoomSensitivity));
        }

        PanAxes = panAxes;
        ZoomAxes = zoomAxes;
        ZoomSensitivity = zoomSensitivity;
    }

    /// <summary>Gets the independently enabled drag axes.</summary>
    public ChartNavigationAxes PanAxes { get; }

    /// <summary>Gets the independently enabled wheel zoom axes.</summary>
    public ChartNavigationAxes ZoomAxes { get; }

    /// <summary>Gets the exponential zoom sensitivity per logical wheel pixel.</summary>
    public double ZoomSensitivity { get; }
}

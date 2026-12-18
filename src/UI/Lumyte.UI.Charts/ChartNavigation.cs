namespace Lumyte.UI.Charts;

/// <summary>Opt-in mouse and touch pan, wheel zoom and two-contact pinch settings.</summary>
public sealed record ChartNavigation
{
    /// <summary>Initializes a new instance of the <see cref="ChartNavigation"/> class.</summary>
    /// <param name="panAxes">Axes moved by mouse or touch dragging.</param>
    /// <param name="zoomAxes">Axes zoomed by wheel input or pinch.</param>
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

    /// <summary>Initializes a new instance of the <see cref="ChartNavigation"/> class with a range constraint.</summary>
    /// <param name="constrainViewport">Pure constraint applied before a gesture range is stored or published.</param>
    /// <param name="panAxes">Axes moved by dragging.</param>
    /// <param name="zoomAxes">Axes changed by wheel input or pinch.</param>
    /// <param name="zoomSensitivity">Positive finite exponential scale.</param>
    public ChartNavigation(Func<ChartViewport, ChartViewport> constrainViewport, ChartNavigationAxes panAxes = ChartNavigationAxes.Both, ChartNavigationAxes zoomAxes = ChartNavigationAxes.Both, double zoomSensitivity = 0.0025)
        : this(panAxes, zoomAxes, zoomSensitivity)
    {
        ArgumentNullException.ThrowIfNull(constrainViewport);
        ConstrainViewport = constrainViewport;
    }

    /// <summary>Gets the optional constraint; it must return a non-null validated range without side effects.</summary>
    public Func<ChartViewport, ChartViewport>? ConstrainViewport { get; }

    /// <summary>Gets the independently enabled drag axes.</summary>
    public ChartNavigationAxes PanAxes { get; }

    /// <summary>Gets the independently enabled wheel zoom axes.</summary>
    public ChartNavigationAxes ZoomAxes { get; }

    /// <summary>Gets the exponential zoom sensitivity per logical wheel pixel.</summary>
    public double ZoomSensitivity { get; }
}

using System.Numerics;
using ChartWidget = Lumyte.UI.Charts.Compose.Definitions.ScatterChart;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Charts;

/// <summary>Owns the visible range and composes a scale with a scatter plot.</summary>
public class ScatterChartElement : UiElement<ChartWidget>
{
    private readonly ChartInspector _inspector = new();
    private readonly ChartNavigator _navigator = new();

    /// <summary>Initializes a new instance of the <see cref="ScatterChartElement"/> class.</summary>
    /// <param name="widget">The initial declaration.</param>
    protected internal ScatterChartElement(ChartWidget widget)
        : base(widget)
    {
    }

    /// <summary>Gets the range owned by this mounted chart.</summary>
    public ChartViewport? Viewport => _navigator.Viewport;

    /// <summary>Gets the currently inspected observation, or null.</summary>
    public ChartSelection? Selection => _inspector.Selection;

    /// <inheritdoc/>
    protected override bool ObservePointerPresence => Widget.Inspection is not null;

    /// <inheritdoc/>
    protected override bool PreservePointerGesture => Widget.Navigation is { } options && (options.PanAxes != ChartNavigationAxes.None || options.ZoomAxes != ChartNavigationAxes.None);

    /// <inheritdoc/>
    protected override bool CanReceiveFocus => Widget.Inspection is not null || Widget.Navigation is not null;

    /// <inheritdoc/>
    protected override UiAutomationActions AutomationActions => Widget.Inspection is null && Widget.Navigation is null ? UiAutomationActions.None : UiAutomationActions.Focus;

    /// <inheritdoc/>
    protected override UiElementContent? BuildContent(Widget next, UiElementBuildContext context)
    {
        var chart = (ChartWidget)next;
        ChartViewport viewport = _navigator.Prepare(chart.Viewport);
        Compose.Definitions.ChartScale scale = Compose.ChartScale(
            viewport: viewport,
            axes: chart.Axes,
            with: chart.Legend is null ? Array.Empty<Action<Widget>>() : new[] { Lumyte.UI.Compose.Flex.Expanded() })[
            Compose.ScatterPlot(series: UiArgument<IReadOnlyList<ChartSeries>>.Constant(chart.Series), markerSize: chart.MarkerSize)];
        Widget content = chart.Legend is null ? scale : Lumyte.UI.Compose.Flex(crossAxisAlignment: UiCrossAxisAlignment.Stretch)[
            scale,
            Compose.ChartLegend(
                series: UiArgument<IReadOnlyList<ChartSeries>>.Constant(chart.Series),
                labels: UiArgument<Lumyte.UI.Media.ITextLayoutProvider?>.Constant(chart.Legend.Labels),
                showLines: false,
                showMarkers: true)];
        return new(_inspector.Wrap(content, chart.Inspection), () =>
        {
            _navigator.Commit(chart.Viewport, viewport, chart.Navigation);
            _inspector.Configure(chart.Inspection, viewport, chart.Series);
        });
    }

    /// <inheritdoc/>
    protected override UiInvalidation CompareConfiguration(ChartWidget previous, ChartWidget next) =>
        previous.Viewport == next.Viewport && previous.Navigation == next.Navigation && previous.OnViewportChanged == next.OnViewportChanged && ReferenceEquals(previous.Axes, next.Axes) && ReferenceEquals(previous.Legend, next.Legend) && ReferenceEquals(previous.Inspection, next.Inspection) && previous.Series.SequenceEqual(next.Series) && previous.MarkerSize == next.MarkerSize
            ? UiInvalidation.None : UiInvalidation.Layout | UiInvalidation.Visual;

    /// <inheritdoc/>
    protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
    {
        Vector2 size = constraints.Constrain(new(320, 160));
        foreach (UiElement child in Children)
        {
            LayoutChild(child, new(size.X, size.X, size.Y, size.Y));
            SetChildOffset(child, Vector2.Zero);
        }

        _inspector.Layout(this);
        return size;
    }

    /// <inheritdoc/>
    protected override UiInputResult OnInput(in UiInputContext context)
    {
        UiInputResult navigation = _navigator.Input(in context, Widget.Navigation, _inspector.Plot, viewport =>
        {
            _inspector.Configure(Widget.Inspection, viewport, Widget.Series);
            InvalidateContent();
            Widget.OnViewportChanged?.Invoke(viewport);
        });
        return navigation == UiInputResult.Handled ? navigation : _inspector.Input(in context);
    }

    /// <inheritdoc/>
    protected override void OnPointerPresenceChanged(UiPointerPresenceState state) => _inspector.Presence(state);

    /// <inheritdoc/>
    protected override void OnUnmounted()
    {
        _navigator.Cancel();
        _inspector.Clear();
    }
}

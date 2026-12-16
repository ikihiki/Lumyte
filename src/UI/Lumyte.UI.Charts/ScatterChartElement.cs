using System.Numerics;
using ChartWidget = Lumyte.UI.Charts.Compose.Definitions.ScatterChart;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Charts;

/// <summary>Owns the visible range and composes a scale with a scatter plot.</summary>
public class ScatterChartElement : UiElement<ChartWidget>
{
    /// <summary>Initializes a new instance of the <see cref="ScatterChartElement"/> class.</summary>
    /// <param name="widget">The initial declaration.</param>
    protected internal ScatterChartElement(ChartWidget widget)
        : base(widget)
    {
    }

    /// <summary>Gets the range owned by this mounted chart.</summary>
    public ChartViewport? Viewport { get; private set; }

    /// <inheritdoc/>
    protected override bool CanReceiveFocus => false;

    /// <inheritdoc/>
    protected override UiAutomationActions AutomationActions => UiAutomationActions.None;

    /// <inheritdoc/>
    protected override UiElementContent? BuildContent(Widget next, UiElementBuildContext context)
    {
        var chart = (ChartWidget)next;
        ChartViewport viewport = chart.Viewport;
        return new(
            Compose.ChartScale(viewport: viewport, axes: chart.Axes)[Compose.ScatterPlot(series: UiArgument<IReadOnlyList<ChartSeries>>.Constant(chart.Series), markerSize: chart.MarkerSize)],
            () => Viewport = viewport);
    }

    /// <inheritdoc/>
    protected override UiInvalidation CompareConfiguration(ChartWidget previous, ChartWidget next) =>
        previous.Viewport == next.Viewport && ReferenceEquals(previous.Axes, next.Axes) && previous.Series.SequenceEqual(next.Series) && previous.MarkerSize == next.MarkerSize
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

        return size;
    }
}

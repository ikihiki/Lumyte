using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using PlotWidget = Lumyte.UI.Charts.Compose.Definitions.ScatterPlot;

namespace Lumyte.UI.Charts;

/// <summary>Draws independent fixed-size markers in its owning scale.</summary>
public class ScatterPlotElement : UiElement<PlotWidget>
{
    private ChartViewport? _projection;

    /// <summary>Initializes a new instance of the <see cref="ScatterPlotElement"/> class.</summary>
    /// <param name="widget">The initial declaration.</param>
    protected internal ScatterPlotElement(PlotWidget widget)
        : base(widget)
    {
    }

    /// <inheritdoc/>
    protected override bool CacheRetainedDrawing => true;

    /// <inheritdoc/>
    protected override bool CanReceiveFocus => false;

    /// <inheritdoc/>
    protected override UiAutomationActions AutomationActions => UiAutomationActions.None;

    private ChartViewport Viewport => (Parent?.Widget as Compose.Definitions.ChartScale)?.Viewport
        ?? throw new InvalidOperationException("ScatterPlot requires a ChartScale parent.");

    internal void RefreshProjection(ChartViewport viewport)
    {
        if (_projection == viewport)
        {
            return;
        }

        _projection = viewport;
        InvalidateLayout();
        InvalidateDrawing();
    }

    /// <inheritdoc/>
    protected override UiInvalidation CompareConfiguration(PlotWidget previous, PlotWidget next) =>
        previous.Series.SequenceEqual(next.Series) && previous.MarkerSize == next.MarkerSize
            ? UiInvalidation.None : UiInvalidation.Layout | UiInvalidation.Visual;

    /// <inheritdoc/>
    protected override Vector2 LayoutOverride(UiBoxConstraints constraints) => constraints.Constrain(new(320, 180));

    /// <inheritdoc/>
    protected override Action<DrawingViewport2D>? CreateViewportContent()
    {
        var content = new ScatterPlotSceneContent();
        return viewport => content.Update(viewport, Widget.Series, Viewport, ContentSize, Widget.MarkerSize);
    }

    /// <inheritdoc/>
    protected override void OnRecord(DrawingCanvas2D canvas)
    {
        if (IsRecordingViewportContent || ContentSize.X <= 0 || ContentSize.Y <= 0)
        {
            return;
        }

        canvas.Save();
        try
        {
            canvas.ClipRect(new(0, 0, ContentSize.X, ContentSize.Y));
            ScatterPlotSceneContent.Record(canvas, Widget.Series, Viewport, ContentSize, Widget.MarkerSize);
        }
        finally
        {
            canvas.Restore();
        }
    }
}

using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using ChartWidget = Lumyte.UI.Charts.Compose.Definitions.LinePlot;

namespace Lumyte.UI.Charts;

/// <summary>Owns clipped geometry and retained drawing for a mounted plot.</summary>
public class LinePlotElement : UiElement<ChartWidget>
{
    private readonly ChartDataCache _data = new();
    private IReadOnlyList<ChartSegment>[] _geometry = [];
    private ChartViewport? _projection;

    /// <summary>Initializes a new instance of the <see cref="LinePlotElement"/> class.</summary>
    /// <param name="widget">The passive declaration.</param>
    protected internal LinePlotElement(ChartWidget widget)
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
        ?? throw new InvalidOperationException("LinePlot requires a ChartScale parent.");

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
    protected override UiInvalidation CompareConfiguration(ChartWidget previous, ChartWidget next) =>
        previous.Series.SequenceEqual(next.Series) && previous.StrokeWidth == next.StrokeWidth
            ? UiInvalidation.None : UiInvalidation.Layout | UiInvalidation.Visual;

    /// <inheritdoc/>
    protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
    {
        // Build before publication of this layout; recording only reads immutable geometry.
        Vector2 size = constraints.Constrain(new(320, 160));
        _geometry = _data.Resolve(Widget.Series, Viewport, size.X, Widget.StrokeWidth / 2).Select(series => LineChartGeometry.BuildForDrawing(series, Viewport, size, Widget.StrokeWidth)).ToArray();
        return size;
    }

    /// <inheritdoc/>
    protected override Action<DrawingViewport2D>? CreateViewportContent()
    {
        var content = new LineChartSceneContent();
        return viewport => content.Update(viewport, _data.Resolve(Widget.Series, Viewport, ContentSize.X, Widget.StrokeWidth / 2), Viewport, ContentSize, Widget.StrokeWidth);
    }

    /// <inheritdoc/>
    protected override void OnUnmounted() => _data.Dispose();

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
            var stroke = new StrokeStyle2D { Width = Widget.StrokeWidth };
            for (int i = 0; i < _geometry.Length; i++)
            {
                foreach (ChartSegment segment in _geometry[i])
                {
                    canvas.DrawLine(segment.Start, segment.End, Widget.Series[i].Color, stroke);
                }
            }
        }
        finally
        {
            canvas.Restore();
        }
    }
}

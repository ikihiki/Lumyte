using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Mathematics.Colors;
using ScaleWidget = Lumyte.UI.Charts.Compose.Definitions.ChartScale;

namespace Lumyte.UI.Charts;

/// <summary>Lays out plot children against one shared coordinate space.</summary>
public class ChartScaleElement : UiElement<ScaleWidget>
{
    private (TextLayout2D X, TextLayout2D Y)[] _labels = [];
    private Vector2 _plotSize;
    private Vector2 _origin;

    /// <summary>Initializes a new instance of the <see cref="ChartScaleElement"/> class.</summary>
    /// <param name="widget">The initial declaration.</param>
    protected internal ChartScaleElement(ScaleWidget widget)
        : base(widget)
    {
    }

    /// <inheritdoc/>
    protected override bool CacheRetainedDrawing => true;

    /// <inheritdoc/>
    protected override UiInvalidation CompareConfiguration(ScaleWidget previous, ScaleWidget next) =>
        previous.Viewport == next.Viewport && ReferenceEquals(previous.Axes, next.Axes) ? UiInvalidation.None : UiInvalidation.Layout | UiInvalidation.Visual;

    /// <inheritdoc/>
    protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
    {
        Vector2 size = constraints.Constrain(new(320, 180));
        Vector2 origin = Widget.Axes is null ? Vector2.Zero : new(Math.Min(64, size.X), Math.Min(12, size.Y));
        Vector2 plotSize = Widget.Axes is null ? size : new(Math.Max(0, size.X - origin.X - 24), Math.Max(0, size.Y - origin.Y - 28));
        var labels = new List<(TextLayout2D X, TextLayout2D Y)>();
        if (Widget.Axes is { } axes)
        {
            for (int i = 0; i <= axes.Intervals; i++)
            {
                double t = (double)i / axes.Intervals;
                ChartViewport range = Widget.Viewport;
                double x = i == axes.Intervals ? range.MaximumX : range.MinimumX + ((range.MaximumX - range.MinimumX) * t);
                double y = i == axes.Intervals ? range.MaximumY : range.MinimumY + ((range.MaximumY - range.MinimumY) * t);
                labels.Add((axes.Labels.CreateLayout(axes.FormatX(x), 64), axes.Labels.CreateLayout(axes.FormatY(y), 56)));
            }
        }

        foreach (UiElement child in GetChildren(Widget.Children))
        {
            if (child is LinePlotElement line)
            {
                line.RefreshProjection(Widget.Viewport);
            }
            else if (child is ScatterPlotElement scatter)
            {
                scatter.RefreshProjection(Widget.Viewport);
            }

            LayoutChild(child, new(plotSize.X, plotSize.X, plotSize.Y, plotSize.Y));
            SetChildOffset(child, origin);
        }

        _labels = labels.ToArray();
        _plotSize = plotSize;
        _origin = origin;
        InvalidateDrawing();
        return size;
    }

    /// <inheritdoc/>
    protected override void OnRecord(DrawingCanvas2D canvas)
    {
        if (_labels.Length < 2 || _plotSize.X <= 0 || _plotSize.Y <= 0)
        {
            return;
        }

        Vector2 bottom = _origin + new Vector2(0, _plotSize.Y);
        canvas.DrawLine(_origin, bottom, SRgba<float>.Black, new StrokeStyle2D { Width = 1 });
        canvas.DrawLine(bottom, bottom + new Vector2(_plotSize.X, 0), SRgba<float>.Black, new StrokeStyle2D { Width = 1 });
        for (int i = 0; i < _labels.Length; i++)
        {
            float t = (float)i / (_labels.Length - 1);
            Vector2 x = bottom + new Vector2(t * _plotSize.X, 0);
            Vector2 y = bottom - new Vector2(0, t * _plotSize.Y);
            canvas.DrawLine(x, x + new Vector2(0, 4), SRgba<float>.Black, new StrokeStyle2D { Width = 1 });
            canvas.DrawLine(y, y - new Vector2(4, 0), SRgba<float>.Black, new StrokeStyle2D { Width = 1 });
            canvas.DrawText(_labels[i].X, x + new Vector2(-_labels[i].X.AdvanceBounds.Width / 2, 6));
            canvas.DrawText(_labels[i].Y, new(0, y.Y - (_labels[i].Y.AdvanceBounds.Height / 2)));
        }
    }
}

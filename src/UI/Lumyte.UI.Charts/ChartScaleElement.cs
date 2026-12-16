using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Mathematics.Colors;
using ScaleWidget = Lumyte.UI.Charts.Compose.Definitions.ChartScale;

namespace Lumyte.UI.Charts;

/// <summary>Lays out plot children against one shared coordinate space.</summary>
public class ChartScaleElement : UiElement<ScaleWidget>
{
    private Tick[] _x = [];
    private Tick[] _y = [];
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
        Tick[] x = [], y = [];
        Vector2 origin = Vector2.Zero, plotSize = size;
        if (Widget.Axes is { } axes)
        {
            ChartViewport range = Widget.Viewport;
            x = Measure(range.MinimumX, range.MaximumX, axes, axes.FormatX);
            y = Measure(range.MinimumY, range.MaximumY, axes, axes.FormatY);
            float halfX = x.Max(t => t.Layout.AdvanceBounds.Width) / 2;
            float halfY = y.Max(t => t.Layout.AdvanceBounds.Height) / 2;
            float left = Math.Min(size.X, Math.Max(y.Max(t => t.Layout.AdvanceBounds.Width) + 8, halfX));
            float right = Math.Min(size.X - left, halfX);
            float top = Math.Min(size.Y, halfY);
            float bottom = Math.Min(size.Y - top, Math.Max(x.Max(t => t.Layout.AdvanceBounds.Height) + 8, halfY));
            origin = new(left, top);
            plotSize = new(size.X - left - right, size.Y - top - bottom);
            x = FilterLabels(x, plotSize.X, horizontal: true);
            y = FilterLabels(y, plotSize.Y, horizontal: false);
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

        _x = x;
        _y = y;
        _plotSize = plotSize;
        _origin = origin;
        InvalidateDrawing();
        return size;
    }

    /// <inheritdoc/>
    protected override void OnRecord(DrawingCanvas2D canvas)
    {
        if (_x.Length == 0 || _y.Length == 0 || _plotSize.X <= 0 || _plotSize.Y <= 0)
        {
            return;
        }

        var stroke = new StrokeStyle2D { Width = 1 };
        Vector2 bottom = _origin + new Vector2(0, _plotSize.Y);
        canvas.DrawLine(_origin, bottom, SRgba<float>.Black, stroke);
        canvas.DrawLine(bottom, bottom + new Vector2(_plotSize.X, 0), SRgba<float>.Black, stroke);
        foreach (Tick tick in _x)
        {
            Vector2 point = bottom + new Vector2(tick.Position * _plotSize.X, 0);
            canvas.DrawLine(point, point + new Vector2(0, 4), SRgba<float>.Black, stroke);
            if (tick.ShowLabel)
            {
                canvas.DrawText(tick.Layout, point + new Vector2(-tick.Layout.AdvanceBounds.Width / 2, 6));
            }
        }

        foreach (Tick tick in _y)
        {
            Vector2 point = bottom - new Vector2(0, tick.Position * _plotSize.Y);
            canvas.DrawLine(point, point - new Vector2(4, 0), SRgba<float>.Black, stroke);
            if (tick.ShowLabel)
            {
                canvas.DrawText(tick.Layout, new(_origin.X - tick.Layout.AdvanceBounds.Width - 8, point.Y - (tick.Layout.AdvanceBounds.Height / 2)));
            }
        }
    }

    private static Tick[] Measure(double minimum, double maximum, ChartAxes axes, Func<double, string> format)
    {
        IReadOnlyList<double> values = axes.AutomaticTicks ? ChartTicks.Create(minimum, maximum, axes.Intervals)
            : Enumerable.Range(0, axes.Intervals + 1).Select(i => i == axes.Intervals ? maximum : minimum + ((maximum - minimum) * ((double)i / axes.Intervals))).ToArray();
        return values.Select(value => new Tick(
            (float)((value - minimum) / (maximum - minimum)),
            axes.Labels.CreateLayout(format(value), float.PositiveInfinity) ?? throw new InvalidOperationException("The text provider returned no snapshot."),
            true)).ToArray();
    }

    private static Tick[] FilterLabels(Tick[] ticks, float extent, bool horizontal)
    {
        float last = float.NegativeInfinity;
        return ticks.Select(tick =>
        {
            float half = (horizontal ? tick.Layout.AdvanceBounds.Width : tick.Layout.AdvanceBounds.Height) / 2;
            float position = tick.Position * extent;
            bool visible = position - half >= last + 4;
            if (visible)
            {
                last = position + half;
            }

            return tick with { ShowLabel = visible };
        }).ToArray();
    }

    private sealed record Tick(float Position, TextLayout2D Layout, bool ShowLabel);
}

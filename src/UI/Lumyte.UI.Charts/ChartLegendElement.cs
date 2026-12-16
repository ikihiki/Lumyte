using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using LegendWidget = Lumyte.UI.Charts.Compose.Definitions.ChartLegend;

namespace Lumyte.UI.Charts;

/// <summary>Measures and records a wrapping series legend.</summary>
public class ChartLegendElement : UiElement<LegendWidget>
{
    private Entry[] _entries = [];

    /// <summary>Initializes a new instance of the <see cref="ChartLegendElement"/> class.</summary>
    /// <param name="widget">The passive declaration.</param>
    protected internal ChartLegendElement(LegendWidget widget)
        : base(widget)
    {
    }

    /// <inheritdoc/>
    protected override bool CacheRetainedDrawing => true;

    /// <inheritdoc/>
    protected override bool CanReceiveFocus => false;

    /// <inheritdoc/>
    protected override UiAutomationActions AutomationActions => UiAutomationActions.None;

    /// <inheritdoc/>
    protected override UiInvalidation CompareConfiguration(LegendWidget previous, LegendWidget next) =>
        previous.Series.SequenceEqual(next.Series) && ReferenceEquals(previous.Labels, next.Labels)
        && previous.ShowLines == next.ShowLines && previous.ShowMarkers == next.ShowMarkers
            ? UiInvalidation.None : UiInvalidation.Layout | UiInvalidation.Visual;

    /// <inheritdoc/>
    protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
    {
        var entries = new List<Entry>();
        float x = 0, y = 0, rowHeight = 0, width = 0;
        foreach (ChartSeries series in Widget.Series)
        {
            TextLayout2D label = Widget.Labels!.CreateLayout(series.Name, Math.Max(0, constraints.MaxWidth - 26))
                ?? throw new InvalidOperationException("The text provider returned no snapshot.");
            float entryWidth = 26 + label.AdvanceBounds.Width;
            if (x > 0 && x + entryWidth > constraints.MaxWidth)
            {
                x = 0;
                y += rowHeight + 4;
                rowHeight = 0;
            }

            float height = Math.Max(12, label.AdvanceBounds.Height);
            entries.Add(new(series, label, new(x, y), height));
            width = Math.Max(width, x + entryWidth);
            rowHeight = Math.Max(rowHeight, height);
            x += entryWidth + 12;
        }

        _entries = entries.ToArray();
        InvalidateDrawing();
        return constraints.Constrain(new(width, y + rowHeight));
    }

    /// <inheritdoc/>
    protected override void OnRecord(DrawingCanvas2D canvas)
    {
        foreach (Entry entry in _entries)
        {
            Vector2 middle = entry.Offset + new Vector2(10, entry.Height / 2);
            if (Widget.ShowLines)
            {
                canvas.DrawLine(middle - new Vector2(10, 0), middle + new Vector2(10, 0), entry.Series.Color, new StrokeStyle2D { Width = 2 });
            }

            if (Widget.ShowMarkers)
            {
                canvas.FillCircle(middle, 3, entry.Series.Color);
            }

            canvas.DrawText(entry.Label, entry.Offset + new Vector2(26, (entry.Height - entry.Label.AdvanceBounds.Height) / 2));
        }
    }

    private sealed record Entry(ChartSeries Series, TextLayout2D Label, Vector2 Offset, float Height);
}

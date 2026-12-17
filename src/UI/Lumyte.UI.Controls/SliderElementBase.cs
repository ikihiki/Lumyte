using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.ControlPrimitives;
using WidgetDefinition = Lumyte.UI.Widget;

namespace Lumyte.UI.Controls;

/// <summary>Adds the standard painter to shared slider interaction and geometry.</summary>
/// <typeparam name="TWidget">The passive declaration.</typeparam>
/// <param name="widget">The initial declaration.</param>
public abstract class SliderElementBase<TWidget>(TWidget widget) : SliderInteractionElementBase<TWidget>(widget)
    where TWidget : WidgetDefinition
{
    /// <summary>Gets the standard track color.</summary>
    protected abstract SRgba<float> TrackColor { get; }

    /// <summary>Gets the standard thumb color.</summary>
    protected abstract SRgba<float> ThumbColor { get; }

    /// <inheritdoc/>
    protected override void RecordOverride(DrawingCanvas2D canvas)
    {
        if (!HasTrackVisual)
        {
            base.RecordOverride(canvas);
            return;
        }

        RecordSelf(canvas);
        foreach (UiElement child in Children)
        {
            RecordChild(child, canvas);
        }

        RecordBuiltinThumbs(canvas);
    }

    /// <inheritdoc/>
    protected override void OnRecord(DrawingCanvas2D canvas)
    {
        if (!HasTrackVisual)
        {
            canvas.FillRect(new(0, 0, ContentSize.X, ContentSize.Y), TrackColor);
            RecordBuiltinThumbs(canvas);
        }
    }

    private void RecordBuiltinThumbs(DrawingCanvas2D canvas)
    {
        int index = 0;
        foreach (double value in ThumbValues)
        {
            if (HasThumbVisualAt(index++))
            {
                continue;
            }

            float position = (float)SliderScale.Fraction(value, Minimum, Maximum);
            if (Reversed)
            {
                position = 1 - position;
            }

            float length = Orientation == UiOrientation.Horizontal ? ContentSize.X : ContentSize.Y;
            float extent = Math.Min(10, length);
            float start = position * Math.Max(0, length - extent);
            canvas.FillRect(Orientation == UiOrientation.Horizontal ? new(start, 0, extent, ContentSize.Y) : new(0, start, ContentSize.X, extent), ThumbColor);
        }
    }
}

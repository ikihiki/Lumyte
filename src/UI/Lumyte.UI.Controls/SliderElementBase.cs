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

    /// <summary>Gets the corner radius for built-in track and thumb drawing.</summary>
    protected virtual float CornerRadius => 0;

    /// <inheritdoc/>
    protected override UiInputResult OnInput(in UiInputContext context)
    {
        bool before = HasAutomationActivePress;
        try
        {
            return base.OnInput(in context);
        }
        finally
        {
            if (before != HasAutomationActivePress)
            {
                InvalidateDrawing();
            }
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerCaptureChanged(UiPointerCaptureState state)
    {
        base.OnPointerCaptureChanged(state);
        InvalidateDrawing();
    }

    /// <inheritdoc/>
    protected override void OnPointerOverChanged(bool isOver) => InvalidateDrawing();

    /// <inheritdoc/>
    protected override void OnEnabledEnvironmentChanged() => InvalidateDrawing();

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
            canvas.FillRoundedRect(new(0, 0, ContentSize.X, ContentSize.Y), CornerRadius, TrackColor);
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
            canvas.FillRoundedRect(Orientation == UiOrientation.Horizontal ? new(start, 0, extent, ContentSize.Y) : new(0, start, ContentSize.X, extent), CornerRadius, ThumbColor);
        }
    }
}

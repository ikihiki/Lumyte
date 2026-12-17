using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.ControlPrimitives;
using WidgetDefinition = Lumyte.UI.Widget;

namespace Lumyte.UI.Controls;

/// <summary>Adds the standard selection mark to the reusable selection behavior.</summary>
/// <typeparam name="TWidget">The declaration type.</typeparam>
/// <param name="widget">The initial declaration.</param>
public abstract class SelectionControlElement<TWidget>(TWidget widget) : SelectionElementBase<TWidget>(widget)
    where TWidget : WidgetDefinition
{
    /// <summary>Gets the standard mark foreground.</summary>
    protected abstract SRgba<float> Foreground { get; }

    /// <summary>Gets the standard mark background.</summary>
    protected abstract SRgba<float> Background { get; }

    /// <summary>Gets the standard mark corner radius.</summary>
    protected virtual float CornerRadius => 0;

    /// <inheritdoc/>
    protected override UiInputResult OnInput(in UiInputContext context)
    {
        bool before = IsPressed;
        try
        {
            return base.OnInput(in context);
        }
        finally
        {
            if (before != IsPressed)
            {
                InvalidateDrawing();
            }
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerCaptureChanged(UiPointerCaptureState state)
    {
        bool before = IsPressed;
        base.OnPointerCaptureChanged(state);
        if (before != IsPressed)
        {
            InvalidateDrawing();
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerOverChanged(bool isOver) => InvalidateDrawing();

    /// <inheritdoc/>
    protected override void OnEnabledEnvironmentChanged() => InvalidateDrawing();

    /// <inheritdoc/>
    protected override void OnRecord(DrawingCanvas2D canvas)
    {
        float size = Math.Min(MarkSize, Math.Min(ContentSize.X, ContentSize.Y));
        if (size <= 0)
        {
            return;
        }

        canvas.FillRoundedRect(new(0, 0, size, size), CornerRadius, Background);
        if (CheckedValue is true)
        {
            canvas.FillRoundedRect(new(size * 0.25f, size * 0.25f, size * 0.5f, size * 0.5f), CornerRadius, Foreground);
        }
        else if (CheckedValue is null)
        {
            canvas.FillRoundedRect(new(size * 0.2f, size * 0.4f, size * 0.6f, size * 0.2f), CornerRadius, Foreground);
        }
    }
}

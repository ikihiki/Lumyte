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

    /// <inheritdoc/>
    protected override void OnRecord(DrawingCanvas2D canvas)
    {
        float size = Math.Min(MarkSize, Math.Min(ContentSize.X, ContentSize.Y));
        if (size <= 0)
        {
            return;
        }

        canvas.FillRect(new(0, 0, size, size), Background);
        if (CheckedValue is true)
        {
            canvas.FillRect(new(size * 0.25f, size * 0.25f, size * 0.5f, size * 0.5f), Foreground);
        }
        else if (CheckedValue is null)
        {
            canvas.FillRect(new(size * 0.2f, size * 0.4f, size * 0.6f, size * 0.2f), Foreground);
        }
    }
}

using Lumyte.Graphics.Drawing2D;

namespace Lumyte.UI;

/// <summary>Implements persistent button behavior independently of replaceable declarations.</summary>
public partial class ButtonElement
{
    /// <inheritdoc/>
    protected override bool UsesDefaultRecordingOrder => GetType() == typeof(ButtonElement) && Widget.BackgroundChildren.Count == 0;

    /// <inheritdoc/>
    protected override void OnRecord(DrawingCanvas2D canvas)
    {
        if (Widget.BackgroundChildren.IsInitialized)
        {
            return;
        }

        Lumyte.Mathematics.Colors.SRgba<float> color = !VisualState.IsEnabled ? _theme.Colors.DisabledSurface
            : IsPressed ? _style.PressedBackground ?? _style.Background ?? _theme.Colors.Primary
            : IsPointerOver ? _style.HoverBackground ?? _style.Background ?? _theme.Colors.Primary
            : _style.Background ?? _theme.Colors.Primary;
        float radius = _style.CornerRadius ?? 4;
        var bounds = new Rect2D(0, 0, ContentSize.X, ContentSize.Y);
        if (Widget.Variant == Lumyte.UI.Controls.ButtonVariant.Filled || IsPressed || IsPointerOver || _style.Background is not null)
        {
            canvas.FillRoundedRect(bounds, radius, color);
        }
        else if (Widget.Variant == Lumyte.UI.Controls.ButtonVariant.Outlined)
        {
            DrawOutline(canvas, radius, VisualState.IsEnabled ? _theme.Colors.Outline : _theme.Colors.OnDisabledSurface);
        }

        if (ReferenceEquals(Surface?.FocusedElement, this))
        {
            DrawOutline(canvas, radius, VisualState.IsEnabled ? _theme.Colors.Outline : _theme.Colors.OnDisabledSurface);
        }
    }

    /// <inheritdoc/>
    protected override void RecordOverride(DrawingCanvas2D canvas)
    {
        foreach (UiElement child in GetChildren(Widget.BackgroundChildren))
        {
            RecordChild(child, canvas);
        }

        RecordSelf(canvas);
        foreach (UiElement child in GetChildren(Widget.Children))
        {
            RecordChild(child, canvas);
        }
    }

    private void DrawOutline(DrawingCanvas2D canvas, float radius, Lumyte.Mathematics.Colors.SRgba<float> color)
    {
        float width = ContentSize.X;
        float height = ContentSize.Y;
        float thickness = Math.Min(1, Math.Min(width, height));
        if (thickness <= 0)
        {
            return;
        }

        float inset = thickness / 2;
        float right = width - inset;
        float bottom = height - inset;
        float rounded = Math.Clamp(radius - inset, 0, Math.Min(right - inset, bottom - inset) / 2);
        float control = rounded * 0.55228475f;
        var path = new PathBuilder2D();
        path.MoveTo(new(inset + rounded, inset));
        path.LineTo(new(right - rounded, inset));
        path.CubicTo(new(right - rounded + control, inset), new(right, inset + rounded - control), new(right, inset + rounded));
        path.LineTo(new(right, bottom - rounded));
        path.CubicTo(new(right, bottom - rounded + control), new(right - rounded + control, bottom), new(right - rounded, bottom));
        path.LineTo(new(inset + rounded, bottom));
        path.CubicTo(new(inset + rounded - control, bottom), new(inset, bottom - rounded + control), new(inset, bottom - rounded));
        path.LineTo(new(inset, inset + rounded));
        path.CubicTo(new(inset, inset + rounded - control), new(inset + rounded - control, inset), new(inset + rounded, inset));
        path.Close();
        canvas.StrokePath(path.Build(), color, new StrokeStyle2D { Width = thickness });
    }
}

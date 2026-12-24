using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.UI.TextEditing;

/// <summary>Draws theme chrome inside the retained self recording without moving editor coordinates.</summary>
public partial class TextBoxElement
{
    private void RecordChrome(DrawingCanvas2D canvas, TextBoxStyle style)
    {
        if (Widget.BackgroundChildren.IsInitialized || ContentSize.X <= 0 || ContentSize.Y <= 0)
        {
            return;
        }

        SRgba<float>? background = IsEffectivelyEnabled ? style.Background : style.DisabledBackground ?? style.Background;
        float radius = style.CornerRadius ?? 0;
        if (background is { A: > 0 } fill)
        {
            canvas.FillRoundedRect(new(0, 0, ContentSize.X, ContentSize.Y), radius, fill);
        }

        float width = Math.Min(style.BorderWidth ?? 0, Math.Min(ContentSize.X, ContentSize.Y) / 2);
        SRgba<float>? border = _focused && IsEffectivelyEnabled ? style.FocusBorderColor ?? style.BorderColor : style.BorderColor;
        if (width <= 0 || border is not { A: > 0 } color)
        {
            return;
        }

        float inset = width / 2;
        float right = ContentSize.X - inset;
        float bottom = ContentSize.Y - inset;
        float r = Math.Clamp(radius - inset, 0, Math.Min(right - inset, bottom - inset) / 2);
        float c = r * 0.55228475f;
        var path = new PathBuilder2D();
        path.MoveTo(new(inset + r, inset));
        path.LineTo(new(right - r, inset));
        path.CubicTo(new(right - r + c, inset), new(right, inset + r - c), new(right, inset + r));
        path.LineTo(new(right, bottom - r));
        path.CubicTo(new(right, bottom - r + c), new(right - r + c, bottom), new(right - r, bottom));
        path.LineTo(new(inset + r, bottom));
        path.CubicTo(new(inset + r - c, bottom), new(inset, bottom - r + c), new(inset, bottom - r));
        path.LineTo(new(inset, inset + r));
        path.CubicTo(new(inset, inset + r - c), new(inset + r - c, inset), new(inset + r, inset));
        path.Close();
        canvas.StrokePath(path.Build(), color, new() { Width = width });
    }
}

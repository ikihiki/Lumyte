using Lumyte.Graphics.Drawing2D;
using Lumyte.UI.Styling;

namespace Lumyte.UI.Controls;

internal sealed class ControlSurfaceAppearance
{
    private ControlSurfaceStyle _value = new();

    internal Action? Prepare(UiElementUpdateContext context, ThemeKey<ControlSurfaceStyle> key, ControlSurfaceStyle? local, Action invalidate)
    {
        UiTheme theme = context.ReadContext(UiThemeContext.Theme, StandardThemes.Light);
        UiStyle scoped = context.ReadContext(UiStyleContext.Style, UiStyle.Empty, static (parent, child) => parent.Overlay(child));
        ControlSurfaceStyle value = theme.Get(key, new ControlSurfaceStyle()).Overlay(scoped.Get(key, new ControlSurfaceStyle()))
            .Overlay(local).ResolveTokens(new(theme, scoped));
        return Equals(value, _value) ? null : () =>
        {
            _value = value;
            invalidate();
        };
    }

    internal void Record(DrawingCanvas2D canvas, Rect2D bounds, bool enabled, bool pressed = false, bool hovered = false, bool selected = false)
    {
        var transparent = new Lumyte.Mathematics.Colors.SRgba<float>(0, 0, 0, 0);
        Lumyte.Mathematics.Colors.SRgba<float> normal = (selected ? _value.SelectedBackground ?? _value.Background : _value.Background) ?? transparent;
        Lumyte.Mathematics.Colors.SRgba<float> fill = UiStyleValues.StateColor(normal, _value.DisabledBackground, _value.PressedBackground, _value.HoverBackground, enabled, pressed, hovered);
        float radius = _value.CornerRadius ?? 0;
        float width = Math.Min(_value.BorderWidth ?? 0, Math.Min(bounds.Width, bounds.Height) / 2);
        if (width > 0 && _value.BorderColor is { A: > 0 } border)
        {
            var path = new PathBuilder2D();

            // A rounded contour is stroked, not filled, so translucent interiors remain correct.
            float left = bounds.X + (width / 2);
            float top = bounds.Y + (width / 2);
            float right = bounds.X + bounds.Width - (width / 2);
            float bottom = bounds.Y + bounds.Height - (width / 2);
            float r = Math.Clamp(radius - (width / 2), 0, Math.Min(right - left, bottom - top) / 2);
            float c = r * 0.55228475f;
            path.MoveTo(new(left + r, top));
            path.LineTo(new(right - r, top));
            path.CubicTo(new(right - r + c, top), new(right, top + r - c), new(right, top + r));
            path.LineTo(new(right, bottom - r));
            path.CubicTo(new(right, bottom - r + c), new(right - r + c, bottom), new(right - r, bottom));
            path.LineTo(new(left + r, bottom));
            path.CubicTo(new(left + r - c, bottom), new(left, bottom - r + c), new(left, bottom - r));
            path.LineTo(new(left, top + r));
            path.CubicTo(new(left, top + r - c), new(left + r - c, top), new(left + r, top));
            path.Close();
            if (fill.A > 0)
            {
                canvas.FillRoundedRect(bounds, radius, fill);
            }

            canvas.StrokePath(path.Build(), border, new() { Width = width });
        }
        else if (fill.A > 0)
        {
            canvas.FillRoundedRect(bounds, radius, fill);
        }
    }
}

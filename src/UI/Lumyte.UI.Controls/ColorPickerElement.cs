using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using ColorWidget = Lumyte.UI.Controls.Compose.Definitions.ColorPicker;

namespace Lumyte.UI.Controls;

/// <summary>Owns accepted color independently of the passive declaration.</summary>
/// <param name="widget">The initial configuration.</param>
public sealed class ColorPickerElement(ColorWidget widget) : UiElement<ColorWidget>(widget)
{
    /// <summary>Gets the accepted unit straight-alpha sRGB color.</summary>
    public SRgba<float> Value { get; private set; } = widget.Value;

    internal static void Validate(ColorWidget declaration)
    {
        SRgba<float> value = declaration.Value;
        if (!Unit(value.R) || !Unit(value.G) || !Unit(value.B) || !Unit(value.A)
            || !double.IsFinite(declaration.Step) || declaration.Step <= 0 || declaration.Step > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(declaration));
        }

        static bool Unit(float channel) => float.IsFinite(channel) && channel >= 0 && channel <= 1;
    }

    /// <inheritdoc/>
    protected override UiElementContent? BuildContent(Widget next, UiElementBuildContext context)
    {
        var declaration = (ColorWidget)next;
        Validate(declaration);
        SRgba<float> color = ReferenceEquals(next, Widget) ? Value : declaration.Value;
        var channels = new List<Widget>();
        string[] names = ["Red", "Green", "Blue", "Alpha"];
        float[] values = [color.R, color.G, color.B, color.A];
        for (int channel = 0; channel < (declaration.ShowAlpha ? 4 : 3); channel++)
        {
            int index = channel;
            Compose.Definitions.Slider slider = Compose.Slider(key: names[index], value: values[index], min: 0, max: 1, step: declaration.Step, height: 24, style: declaration.ChannelStyle, automationName: names[index], onChanged: value => Accept(declaration, index, (float)value), onCommitted: _ => Commit(declaration));
            slider.AdoptValueOnAppearanceUpdate = true;
            channels.Add(slider);
        }

        return new UiElementContent(CoreCompose.Flex(orientation: UiOrientation.Vertical, spacing: 4, crossAxisAlignment: UiCrossAxisAlignment.Stretch)[channels.ToArray()]);
    }

    /// <inheritdoc/>
    protected override Action? PrepareUpdate(ColorWidget next, UiElementUpdateContext context)
    {
        Validate(next);
        if (ReferenceEquals(next, Widget))
        {
            return null;
        }

        context.CancelInput();
        return () =>
        {
            Value = next.Value;
            InvalidateDrawing();
        };
    }

    /// <inheritdoc/>
    protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
    {
        float width = constraints.HasBoundedWidth ? constraints.MaxWidth : 240;
        Vector2 channels = LayoutChild(Children[0], new(0, width, 0, Math.Max(0, constraints.MaxHeight - 36)));
        SetChildOffset(Children[0], new(0, 36));
        return constraints.Constrain(new(Math.Max(channels.X, width), channels.Y + 36));
    }

    /// <inheritdoc/>
    protected override void OnRecord(DrawingCanvas2D canvas)
    {
        float height = Math.Min(28, ContentSize.Y);
        for (int row = 0; row * 8 < height; row++)
        {
            for (int column = 0; column * 8 < ContentSize.X; column++)
            {
                float shade = (row + column) % 2 == 0 ? 0.8f : 0.5f;
                canvas.FillRect(new(column * 8, row * 8, Math.Min(8, ContentSize.X - (column * 8)), Math.Min(8, height - (row * 8))), new SRgba<float>(shade, shade, shade, 1));
            }
        }

        canvas.FillRect(new(0, 0, ContentSize.X, height), Value);
    }

    private void Accept(ColorWidget declaration, int channel, float value)
    {
        if (!IsMounted || !ReferenceEquals(Widget, declaration))
        {
            return;
        }

        SRgba<float> next = channel switch
        {
            0 => new(value, Value.G, Value.B, Value.A),
            1 => new(Value.R, value, Value.B, Value.A),
            2 => new(Value.R, Value.G, value, Value.A),
            _ => new(Value.R, Value.G, Value.B, value),
        };
        if (next != Value)
        {
            Value = next;
            InvalidateDrawing();
            declaration.OnChanged?.Invoke(next);
        }
    }

    private void Commit(ColorWidget declaration)
    {
        if (IsMounted && ReferenceEquals(Widget, declaration))
        {
            declaration.OnCommitted?.Invoke(Value);
        }
    }
}

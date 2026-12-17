using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.Controls;

/// <summary>Immutable standard button appearance with explicit color overrides.</summary>
public sealed record ButtonStyle
{
    /// <summary>Gets the component theme identity.</summary>
    public static ThemeKey<ButtonStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local));

    /// <summary>Gets the default appearance.</summary>
    public static ButtonStyle Default { get; } = new();

    /// <summary>Gets an optional background overriding the primary token.</summary>
    public SRgba<float>? Background { get; init; }

    /// <summary>Gets an optional held background.</summary>
    public SRgba<float>? PressedBackground { get; init; }

    /// <summary>Gets an optional hover background.</summary>
    public SRgba<float>? HoverBackground { get; init; }

    /// <summary>Gets the corner radius in logical units.</summary>
    public float? CornerRadius { get; init; }

    internal ButtonStyle Overlay(ButtonStyle? patch) => patch is null ? this : this with
    {
        Background = patch.Background ?? Background,
        PressedBackground = patch.PressedBackground ?? PressedBackground,
        HoverBackground = patch.HoverBackground ?? HoverBackground,
        CornerRadius = patch.CornerRadius ?? CornerRadius,
    };

    internal void Validate()
    {
        if (CornerRadius is { } radius && (!float.IsFinite(radius) || radius < 0))
        {
            throw new ArgumentOutOfRangeException(nameof(CornerRadius));
        }

        if (Background is { } background)
        {
            ControlStyle.Validate(background);
        }

        if (HoverBackground is { } hover)
        {
            ControlStyle.Validate(hover);
        }

        if (PressedBackground is { } pressed)
        {
            ControlStyle.Validate(pressed);
        }
    }
}

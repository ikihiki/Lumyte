using Lumyte.Mathematics.Colors;

namespace Lumyte.UI.Styling;

/// <summary>Validates resource-free appearance values shared by component libraries.</summary>
public static class UiStyleValues
{
    /// <summary>Validates an optional unit sRGB color.</summary>
    /// <param name="value">The optional override.</param>
    /// <param name="name">The diagnostic parameter name.</param>
    /// <returns>The validated override.</returns>
    public static SRgba<float>? Color(SRgba<float>? value, string name)
    {
        if (value is { } color)
        {
            UiColorPolicy.Unit(color, name);
        }

        return value;
    }

    /// <summary>Validates an optional finite nonnegative dimension.</summary>
    /// <param name="value">The optional override.</param>
    /// <param name="name">The diagnostic parameter name.</param>
    /// <returns>The validated override.</returns>
    public static float? Dimension(float? value, string name)
    {
        if (value is { } number && (!float.IsFinite(number) || number < 0))
        {
            throw new ArgumentOutOfRangeException(name);
        }

        return value;
    }

    /// <summary>Selects a state-specific color with a normal fallback.</summary>
    /// <param name="normal">The normal color.</param>
    /// <param name="disabled">The disabled override.</param>
    /// <param name="pressed">The pressed override.</param>
    /// <param name="hover">The hover override.</param>
    /// <param name="enabled">Effective enablement.</param>
    /// <param name="isPressed">Current press state.</param>
    /// <param name="isOver">Current hover state.</param>
    /// <returns>The resolved state color.</returns>
    public static SRgba<float> StateColor(SRgba<float> normal, SRgba<float>? disabled, SRgba<float>? pressed, SRgba<float>? hover, bool enabled, bool isPressed, bool isOver) =>
        !enabled ? disabled ?? normal : isPressed ? pressed ?? normal : isOver ? hover ?? normal : normal;
}

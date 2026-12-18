using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.Collections;

/// <summary>Immutable theme-aware ComboBox appearance; null properties inherit.</summary>
public sealed record ComboBoxStyle : IUiComponentStyle<ComboBoxStyle>
{
    /// <summary>Gets the shared appearance identity.</summary>
    public static ThemeKey<ComboBoxStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local));

    /// <summary>Gets the optional Background override.</summary>
    public SRgba<float>? Background { get; init => field = UiStyleValues.Color(value, nameof(Background)); }

    /// <summary>Gets the optional HoverBackground override.</summary>
    public SRgba<float>? HoverBackground { get; init => field = UiStyleValues.Color(value, nameof(HoverBackground)); }

    /// <summary>Gets the optional DisabledBackground override.</summary>
    public SRgba<float>? DisabledBackground { get; init => field = UiStyleValues.Color(value, nameof(DisabledBackground)); }

    /// <summary>Gets the optional CornerRadius in logical units.</summary>
    public float? CornerRadius { get; init => field = UiStyleValues.Dimension(value, nameof(CornerRadius)); }

    /// <inheritdoc/>
    public static ComboBoxStyle CreateDefault(UiTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        return new()
        {
            Background = theme.Colors.Surface,
            HoverBackground = theme.Colors.DisabledSurface,
            DisabledBackground = theme.Colors.DisabledSurface,
            CornerRadius = 4,
        };
    }

    /// <inheritdoc/>
    public ComboBoxStyle Overlay(ComboBoxStyle? local) => local is null ? this : this with
    {
        Background = local.Background ?? Background,
        HoverBackground = local.HoverBackground ?? HoverBackground,
        DisabledBackground = local.DisabledBackground ?? DisabledBackground,
        CornerRadius = local.CornerRadius ?? CornerRadius,
    };

    /// <inheritdoc/>
    public void Validate()
    {
        _ = UiStyleValues.Color(Background, nameof(Background));
        _ = UiStyleValues.Color(HoverBackground, nameof(HoverBackground));
        _ = UiStyleValues.Color(DisabledBackground, nameof(DisabledBackground));
        _ = UiStyleValues.Dimension(CornerRadius, nameof(CornerRadius));
    }
}

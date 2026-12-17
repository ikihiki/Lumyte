using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.Controls;

/// <summary>Immutable theme-aware MenuItem appearance; null properties inherit.</summary>
public sealed record MenuItemStyle : IUiComponentStyle<MenuItemStyle>
{
    /// <summary>Gets the shared appearance identity.</summary>
    public static ThemeKey<MenuItemStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local));

    /// <summary>Gets the optional Foreground override.</summary>
    public SRgba<float>? Foreground { get; init => field = UiStyleValues.Color(value, nameof(Foreground)); }

    /// <summary>Gets the optional DisabledForeground override.</summary>
    public SRgba<float>? DisabledForeground { get; init => field = UiStyleValues.Color(value, nameof(DisabledForeground)); }

    /// <inheritdoc/>
    public static MenuItemStyle CreateDefault(UiTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        return new()
        {
            Foreground = theme.Colors.OnSurface,
            DisabledForeground = theme.Colors.OnDisabledSurface,
        };
    }

    /// <inheritdoc/>
    public MenuItemStyle Overlay(MenuItemStyle? local) => local is null ? this : this with
    {
        Foreground = local.Foreground ?? Foreground,
        DisabledForeground = local.DisabledForeground ?? DisabledForeground,
    };

    /// <inheritdoc/>
    public void Validate()
    {
        _ = UiStyleValues.Color(Foreground, nameof(Foreground));
        _ = UiStyleValues.Color(DisabledForeground, nameof(DisabledForeground));
    }
}

using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.Controls;

/// <summary>Immutable theme-aware MenuItem appearance; null properties inherit.</summary>
public sealed record MenuItemStyle : IUiComponentStyle<MenuItemStyle>
{
    /// <summary>Gets the shared appearance identity.</summary>
    public static ThemeKey<MenuItemStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local), static _ => new()
    {
        ForegroundToken = ThemeTokens.Colors.OnSurface,
        DisabledForegroundToken = ThemeTokens.Colors.OnDisabledSurface,
    });

    /// <summary>Gets the optional token supplying Foreground when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? ForegroundToken { get; init; }

    /// <summary>Gets the optional token supplying DisabledForeground when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? DisabledForegroundToken { get; init; }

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
        Foreground = local.Foreground ?? (local.ForegroundToken is null ? Foreground : null),
        ForegroundToken = local.Foreground is not null ? null : local.ForegroundToken ?? ForegroundToken,
        DisabledForeground = local.DisabledForeground ?? (local.DisabledForegroundToken is null ? DisabledForeground : null),
        DisabledForegroundToken = local.DisabledForeground is not null ? null : local.DisabledForegroundToken ?? DisabledForegroundToken,
    };

    /// <summary>Resolves token references after all property overlays.</summary>
    /// <param name="resolver">The current token environment.</param>
    /// <returns>A concrete immutable style.</returns>
    public MenuItemStyle ResolveTokens(ThemeResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        MenuItemStyle value = this with
        {
            Foreground = Foreground ?? (ForegroundToken is { } tokenForeground ? resolver.Resolve(tokenForeground) : (SRgba<float>?)null),
            ForegroundToken = null,
            DisabledForeground = DisabledForeground ?? (DisabledForegroundToken is { } tokenDisabledForeground ? resolver.Resolve(tokenDisabledForeground) : (SRgba<float>?)null),
            DisabledForegroundToken = null,
        };
        value.Validate();
        return value;
    }

    /// <inheritdoc/>
    public void Validate()
    {
        _ = UiStyleValues.Color(Foreground, nameof(Foreground));
        _ = UiStyleValues.Color(DisabledForeground, nameof(DisabledForeground));
    }
}

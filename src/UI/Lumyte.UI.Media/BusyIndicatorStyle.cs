using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.Media;

/// <summary>Immutable theme-aware BusyIndicator appearance; null properties inherit.</summary>
public sealed record BusyIndicatorStyle : IUiComponentStyle<BusyIndicatorStyle>
{
    /// <summary>Gets the shared appearance identity.</summary>
    public static ThemeKey<BusyIndicatorStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local), static _ => new()
    {
        ColorToken = ThemeTokens.Colors.Primary,
    });

    /// <summary>Gets the optional token supplying Color when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? ColorToken { get; init; }

    /// <summary>Gets the optional Color override.</summary>
    public SRgba<float>? Color { get; init => field = UiStyleValues.Color(value, nameof(Color)); }

    /// <inheritdoc/>
    public static BusyIndicatorStyle CreateDefault(UiTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        return new()
        {
            Color = theme.Colors.Primary,
        };
    }

    /// <inheritdoc/>
    public BusyIndicatorStyle Overlay(BusyIndicatorStyle? local) => local is null ? this : this with
    {
        Color = local.Color ?? (local.ColorToken is null ? Color : null),
        ColorToken = local.Color is not null ? null : local.ColorToken ?? ColorToken,
    };

    /// <summary>Resolves token references after all property overlays.</summary>
    /// <param name="resolver">The current token environment.</param>
    /// <returns>A concrete immutable style.</returns>
    public BusyIndicatorStyle ResolveTokens(ThemeResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        BusyIndicatorStyle value = this with
        {
            Color = Color ?? (ColorToken is { } tokenColor ? resolver.Resolve(tokenColor) : (SRgba<float>?)null),
            ColorToken = null,
        };
        value.Validate();
        return value;
    }

    /// <inheritdoc/>
    public void Validate() => _ = UiStyleValues.Color(Color, nameof(Color));
}

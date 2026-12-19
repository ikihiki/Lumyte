using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.Collections;

/// <summary>Immutable theme-aware CollectionItem appearance; null properties inherit.</summary>
public sealed record CollectionItemStyle : IUiComponentStyle<CollectionItemStyle>
{
    /// <summary>Gets the shared appearance identity.</summary>
    public static ThemeKey<CollectionItemStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local), static _ => new()
    {
        BackgroundToken = ThemeTokens.Colors.Surface,
        HoverBackgroundToken = StandardAppearance.Hover,
        SelectedBackgroundToken = StandardAppearance.Selection,
    });

    /// <summary>Gets the optional token supplying GlyphColor when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? GlyphColorToken { get; init; }

    /// <summary>Gets the optional token supplying DisabledGlyphColor when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? DisabledGlyphColorToken { get; init; }

    /// <summary>Gets the optional token supplying Background when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? BackgroundToken { get; init; }

    /// <summary>Gets the optional token supplying SelectedBackground when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? SelectedBackgroundToken { get; init; }

    /// <summary>Gets the optional token supplying HoverBackground when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? HoverBackgroundToken { get; init; }

    /// <summary>Gets the optional token supplying DisabledBackground when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? DisabledBackgroundToken { get; init; }

    /// <summary>Gets the optional GlyphColor override.</summary>
    public SRgba<float>? GlyphColor { get; init => field = UiStyleValues.Color(value, nameof(GlyphColor)); }

    /// <summary>Gets the optional DisabledGlyphColor override.</summary>
    public SRgba<float>? DisabledGlyphColor { get; init => field = UiStyleValues.Color(value, nameof(DisabledGlyphColor)); }

    /// <summary>Gets the optional Background override.</summary>
    public SRgba<float>? Background { get; init => field = UiStyleValues.Color(value, nameof(Background)); }

    /// <summary>Gets the optional SelectedBackground override.</summary>
    public SRgba<float>? SelectedBackground { get; init => field = UiStyleValues.Color(value, nameof(SelectedBackground)); }

    /// <summary>Gets the optional HoverBackground override.</summary>
    public SRgba<float>? HoverBackground { get; init => field = UiStyleValues.Color(value, nameof(HoverBackground)); }

    /// <summary>Gets the optional DisabledBackground override.</summary>
    public SRgba<float>? DisabledBackground { get; init => field = UiStyleValues.Color(value, nameof(DisabledBackground)); }

    /// <inheritdoc/>
    public static CollectionItemStyle CreateDefault(UiTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        return new()
        {
            GlyphColor = theme.Colors.OnSurface,
            DisabledGlyphColor = theme.Colors.OnDisabledSurface,
            Background = new(0, 0, 0, 0),
            SelectedBackground = new(theme.Colors.Primary.R, theme.Colors.Primary.G, theme.Colors.Primary.B, 0.2f),
            HoverBackground = new(theme.Colors.Primary.R, theme.Colors.Primary.G, theme.Colors.Primary.B, 0.1f),
            DisabledBackground = new(0, 0, 0, 0),
        };
    }

    /// <inheritdoc/>
    public CollectionItemStyle Overlay(CollectionItemStyle? local) => local is null ? this : this with
    {
        GlyphColor = local.GlyphColor ?? (local.GlyphColorToken is null ? GlyphColor : null),
        GlyphColorToken = local.GlyphColor is not null ? null : local.GlyphColorToken ?? GlyphColorToken,
        DisabledGlyphColor = local.DisabledGlyphColor ?? (local.DisabledGlyphColorToken is null ? DisabledGlyphColor : null),
        DisabledGlyphColorToken = local.DisabledGlyphColor is not null ? null : local.DisabledGlyphColorToken ?? DisabledGlyphColorToken,
        Background = local.Background ?? (local.BackgroundToken is null ? Background : null),
        BackgroundToken = local.Background is not null ? null : local.BackgroundToken ?? BackgroundToken,
        SelectedBackground = local.SelectedBackground ?? (local.SelectedBackgroundToken is null ? SelectedBackground : null),
        SelectedBackgroundToken = local.SelectedBackground is not null ? null : local.SelectedBackgroundToken ?? SelectedBackgroundToken,
        HoverBackground = local.HoverBackground ?? (local.HoverBackgroundToken is null ? HoverBackground : null),
        HoverBackgroundToken = local.HoverBackground is not null ? null : local.HoverBackgroundToken ?? HoverBackgroundToken,
        DisabledBackground = local.DisabledBackground ?? (local.DisabledBackgroundToken is null ? DisabledBackground : null),
        DisabledBackgroundToken = local.DisabledBackground is not null ? null : local.DisabledBackgroundToken ?? DisabledBackgroundToken,
    };

    /// <summary>Resolves token references after all property overlays.</summary>
    /// <param name="resolver">The current token environment.</param>
    /// <returns>A concrete immutable style.</returns>
    public CollectionItemStyle ResolveTokens(ThemeResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        CollectionItemStyle value = this with
        {
            GlyphColor = GlyphColor ?? (GlyphColorToken is { } tokenGlyphColor ? resolver.Resolve(tokenGlyphColor) : (SRgba<float>?)null),
            GlyphColorToken = null,
            DisabledGlyphColor = DisabledGlyphColor ?? (DisabledGlyphColorToken is { } tokenDisabledGlyphColor ? resolver.Resolve(tokenDisabledGlyphColor) : (SRgba<float>?)null),
            DisabledGlyphColorToken = null,
            Background = Background ?? (BackgroundToken is { } tokenBackground ? resolver.Resolve(tokenBackground) : (SRgba<float>?)null),
            BackgroundToken = null,
            SelectedBackground = SelectedBackground ?? (SelectedBackgroundToken is { } tokenSelectedBackground ? resolver.Resolve(tokenSelectedBackground) : (SRgba<float>?)null),
            SelectedBackgroundToken = null,
            HoverBackground = HoverBackground ?? (HoverBackgroundToken is { } tokenHoverBackground ? resolver.Resolve(tokenHoverBackground) : (SRgba<float>?)null),
            HoverBackgroundToken = null,
            DisabledBackground = DisabledBackground ?? (DisabledBackgroundToken is { } tokenDisabledBackground ? resolver.Resolve(tokenDisabledBackground) : (SRgba<float>?)null),
            DisabledBackgroundToken = null,
        };
        value.Validate();
        return value;
    }

    /// <inheritdoc/>
    public void Validate()
    {
        _ = UiStyleValues.Color(GlyphColor, nameof(GlyphColor));
        _ = UiStyleValues.Color(DisabledGlyphColor, nameof(DisabledGlyphColor));
        _ = UiStyleValues.Color(Background, nameof(Background));
        _ = UiStyleValues.Color(SelectedBackground, nameof(SelectedBackground));
        _ = UiStyleValues.Color(HoverBackground, nameof(HoverBackground));
        _ = UiStyleValues.Color(DisabledBackground, nameof(DisabledBackground));
    }
}

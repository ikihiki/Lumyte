using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.Collections;

/// <summary>Immutable theme-aware ComboBox appearance; null properties inherit.</summary>
public sealed record ComboBoxStyle : IUiComponentStyle<ComboBoxStyle>
{
    /// <summary>Gets the shared appearance identity.</summary>
    public static ThemeKey<ComboBoxStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local), static _ => new()
    {
        CornerRadiusToken = StandardAppearance.Radius,
        BackgroundToken = StandardAppearance.Raised,
        HoverBackgroundToken = StandardAppearance.Hover,
    });

    /// <summary>Gets the optional token supplying Background when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? BackgroundToken { get; init; }

    /// <summary>Gets the optional token supplying HoverBackground when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? HoverBackgroundToken { get; init; }

    /// <summary>Gets the optional token supplying DisabledBackground when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? DisabledBackgroundToken { get; init; }

    /// <summary>Gets the optional token supplying CornerRadius when no fixed value is specified.</summary>
    public ThemeToken<float>? CornerRadiusToken { get; init; }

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
        Background = local.Background ?? (local.BackgroundToken is null ? Background : null),
        BackgroundToken = local.Background is not null ? null : local.BackgroundToken ?? BackgroundToken,
        HoverBackground = local.HoverBackground ?? (local.HoverBackgroundToken is null ? HoverBackground : null),
        HoverBackgroundToken = local.HoverBackground is not null ? null : local.HoverBackgroundToken ?? HoverBackgroundToken,
        DisabledBackground = local.DisabledBackground ?? (local.DisabledBackgroundToken is null ? DisabledBackground : null),
        DisabledBackgroundToken = local.DisabledBackground is not null ? null : local.DisabledBackgroundToken ?? DisabledBackgroundToken,
        CornerRadius = local.CornerRadius ?? (local.CornerRadiusToken is null ? CornerRadius : null),
        CornerRadiusToken = local.CornerRadius is not null ? null : local.CornerRadiusToken ?? CornerRadiusToken,
    };

    /// <summary>Resolves token references after all property overlays.</summary>
    /// <param name="resolver">The current token environment.</param>
    /// <returns>A concrete immutable style.</returns>
    public ComboBoxStyle ResolveTokens(ThemeResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ComboBoxStyle value = this with
        {
            Background = Background ?? (BackgroundToken is { } tokenBackground ? resolver.Resolve(tokenBackground) : (SRgba<float>?)null),
            BackgroundToken = null,
            HoverBackground = HoverBackground ?? (HoverBackgroundToken is { } tokenHoverBackground ? resolver.Resolve(tokenHoverBackground) : (SRgba<float>?)null),
            HoverBackgroundToken = null,
            DisabledBackground = DisabledBackground ?? (DisabledBackgroundToken is { } tokenDisabledBackground ? resolver.Resolve(tokenDisabledBackground) : (SRgba<float>?)null),
            DisabledBackgroundToken = null,
            CornerRadius = CornerRadius ?? (CornerRadiusToken is { } tokenCornerRadius ? resolver.Resolve(tokenCornerRadius) : (float?)null),
            CornerRadiusToken = null,
        };
        value.Validate();
        return value;
    }

    /// <inheritdoc/>
    public void Validate()
    {
        _ = UiStyleValues.Color(Background, nameof(Background));
        _ = UiStyleValues.Color(HoverBackground, nameof(HoverBackground));
        _ = UiStyleValues.Color(DisabledBackground, nameof(DisabledBackground));
        _ = UiStyleValues.Dimension(CornerRadius, nameof(CornerRadius));
    }
}

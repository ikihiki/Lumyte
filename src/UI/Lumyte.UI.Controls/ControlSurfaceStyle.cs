using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.Controls;

/// <summary>Immutable surface appearance shared by composite controls; each control has its own theme key.</summary>
public sealed record ControlSurfaceStyle
{
    /// <summary>Gets a transparent surface patch for implementation-only content groups.</summary>
    public static ControlSurfaceStyle Transparent { get; } = new()
    {
        Background = new(0, 0, 0, 0),
        HoverBackground = new(0, 0, 0, 0),
        PressedBackground = new(0, 0, 0, 0),
        SelectedBackground = new(0, 0, 0, 0),
        DisabledBackground = new(0, 0, 0, 0),
        BorderWidth = 0,
    };

    /// <summary>Gets the Expander surface identity.</summary>
    public static ThemeKey<ControlSurfaceStyle> ExpanderKey { get; } = new(static (parent, local) => parent.Overlay(local), static _ => new()
    {
        BackgroundToken = ThemeTokens.Colors.Surface,
        HoverBackgroundToken = StandardAppearance.Hover,
        PressedBackgroundToken = StandardAppearance.Selection,
        SelectedBackgroundToken = StandardAppearance.Selection,
        DisabledBackgroundToken = ThemeTokens.Colors.DisabledSurface,
        CornerRadiusToken = StandardAppearance.Radius,
    });

    /// <summary>Gets the TabItem surface identity.</summary>
    public static ThemeKey<ControlSurfaceStyle> TabItemKey { get; } = new(static (parent, local) => parent.Overlay(local), static _ => new()
    {
        BackgroundToken = ThemeTokens.Colors.Surface,
        HoverBackgroundToken = StandardAppearance.Hover,
        PressedBackgroundToken = StandardAppearance.Selection,
        SelectedBackgroundToken = StandardAppearance.Selection,
        DisabledBackgroundToken = ThemeTokens.Colors.DisabledSurface,
        CornerRadiusToken = StandardAppearance.Radius,
    });

    /// <summary>Gets the TabView surface identity.</summary>
    public static ThemeKey<ControlSurfaceStyle> TabViewKey { get; } = new(static (parent, local) => parent.Overlay(local), static _ => new()
    {
        BackgroundToken = StandardAppearance.Raised,
        BorderColorToken = ThemeTokens.Colors.DisabledSurface,
        DisabledBackgroundToken = ThemeTokens.Colors.DisabledSurface,
        CornerRadiusToken = StandardAppearance.Radius,
        BorderWidth = 1,
    });

    /// <summary>Gets the Menu surface identity.</summary>
    public static ThemeKey<ControlSurfaceStyle> MenuKey { get; } = new(static (parent, local) => parent.Overlay(local), static _ => new()
    {
        BackgroundToken = StandardAppearance.Raised,
        BorderColorToken = ThemeTokens.Colors.DisabledSurface,
        DisabledBackgroundToken = ThemeTokens.Colors.DisabledSurface,
        CornerRadiusToken = StandardAppearance.Radius,
        BorderWidth = 1,
    });

    /// <summary>Gets the DialogContent surface identity.</summary>
    public static ThemeKey<ControlSurfaceStyle> DialogContentKey { get; } = new(static (parent, local) => parent.Overlay(local), static _ => new()
    {
        BackgroundToken = StandardAppearance.Raised,
        BorderColorToken = ThemeTokens.Colors.DisabledSurface,
        DisabledBackgroundToken = ThemeTokens.Colors.DisabledSurface,
        CornerRadiusToken = StandardAppearance.Radius,
        BorderWidth = 1,
    });

    /// <summary>Gets the Toast surface identity.</summary>
    public static ThemeKey<ControlSurfaceStyle> ToastKey { get; } = new(static (parent, local) => parent.Overlay(local), static _ => new()
    {
        BackgroundToken = StandardAppearance.Raised,
        BorderColorToken = ThemeTokens.Colors.DisabledSurface,
        DisabledBackgroundToken = ThemeTokens.Colors.DisabledSurface,
        CornerRadiusToken = StandardAppearance.Radius,
        BorderWidth = 1,
    });

    /// <summary>Gets the optional Background token.</summary>
    public ThemeToken<SRgba<float>>? BackgroundToken { get; init; }

    /// <summary>Gets the optional Background override; null inherits.</summary>
    public SRgba<float>? Background { get; init => field = UiStyleValues.Color(value, nameof(Background)); }

    /// <summary>Gets the optional HoverBackground token.</summary>
    public ThemeToken<SRgba<float>>? HoverBackgroundToken { get; init; }

    /// <summary>Gets the optional HoverBackground override; null inherits.</summary>
    public SRgba<float>? HoverBackground { get; init => field = UiStyleValues.Color(value, nameof(HoverBackground)); }

    /// <summary>Gets the optional PressedBackground token.</summary>
    public ThemeToken<SRgba<float>>? PressedBackgroundToken { get; init; }

    /// <summary>Gets the optional PressedBackground override; null inherits.</summary>
    public SRgba<float>? PressedBackground { get; init => field = UiStyleValues.Color(value, nameof(PressedBackground)); }

    /// <summary>Gets the optional SelectedBackground token.</summary>
    public ThemeToken<SRgba<float>>? SelectedBackgroundToken { get; init; }

    /// <summary>Gets the optional SelectedBackground override; null inherits.</summary>
    public SRgba<float>? SelectedBackground { get; init => field = UiStyleValues.Color(value, nameof(SelectedBackground)); }

    /// <summary>Gets the optional DisabledBackground token.</summary>
    public ThemeToken<SRgba<float>>? DisabledBackgroundToken { get; init; }

    /// <summary>Gets the optional DisabledBackground override; null inherits.</summary>
    public SRgba<float>? DisabledBackground { get; init => field = UiStyleValues.Color(value, nameof(DisabledBackground)); }

    /// <summary>Gets the optional BorderColor token.</summary>
    public ThemeToken<SRgba<float>>? BorderColorToken { get; init; }

    /// <summary>Gets the optional BorderColor override; null inherits.</summary>
    public SRgba<float>? BorderColor { get; init => field = UiStyleValues.Color(value, nameof(BorderColor)); }

    /// <summary>Gets the optional CornerRadius token.</summary>
    public ThemeToken<float>? CornerRadiusToken { get; init; }

    /// <summary>Gets the optional CornerRadius override; null inherits.</summary>
    public float? CornerRadius { get; init => field = UiStyleValues.Dimension(value, nameof(CornerRadius)); }

    /// <summary>Gets the optional BorderWidth token.</summary>
    public ThemeToken<float>? BorderWidthToken { get; init; }

    /// <summary>Gets the optional BorderWidth override; null inherits.</summary>
    public float? BorderWidth { get; init => field = UiStyleValues.Dimension(value, nameof(BorderWidth)); }

    /// <summary>Overlays only the specified properties.</summary>
    /// <param name="local">The nearest patch.</param>
    /// <returns>The independent merged appearance.</returns>
    public ControlSurfaceStyle Overlay(ControlSurfaceStyle? local) => local is null ? this : this with
    {
        Background = local.Background ?? (local.BackgroundToken is null ? Background : null),
        BackgroundToken = local.Background is not null ? null : local.BackgroundToken ?? BackgroundToken,
        HoverBackground = local.HoverBackground ?? (local.HoverBackgroundToken is null ? HoverBackground : null),
        HoverBackgroundToken = local.HoverBackground is not null ? null : local.HoverBackgroundToken ?? HoverBackgroundToken,
        PressedBackground = local.PressedBackground ?? (local.PressedBackgroundToken is null ? PressedBackground : null),
        PressedBackgroundToken = local.PressedBackground is not null ? null : local.PressedBackgroundToken ?? PressedBackgroundToken,
        SelectedBackground = local.SelectedBackground ?? (local.SelectedBackgroundToken is null ? SelectedBackground : null),
        SelectedBackgroundToken = local.SelectedBackground is not null ? null : local.SelectedBackgroundToken ?? SelectedBackgroundToken,
        DisabledBackground = local.DisabledBackground ?? (local.DisabledBackgroundToken is null ? DisabledBackground : null),
        DisabledBackgroundToken = local.DisabledBackground is not null ? null : local.DisabledBackgroundToken ?? DisabledBackgroundToken,
        BorderColor = local.BorderColor ?? (local.BorderColorToken is null ? BorderColor : null),
        BorderColorToken = local.BorderColor is not null ? null : local.BorderColorToken ?? BorderColorToken,
        CornerRadius = local.CornerRadius ?? (local.CornerRadiusToken is null ? CornerRadius : null),
        CornerRadiusToken = local.CornerRadius is not null ? null : local.CornerRadiusToken ?? CornerRadiusToken,
        BorderWidth = local.BorderWidth ?? (local.BorderWidthToken is null ? BorderWidth : null),
        BorderWidthToken = local.BorderWidth is not null ? null : local.BorderWidthToken ?? BorderWidthToken,
    };

    /// <summary>Resolves token references after all overlays.</summary>
    /// <param name="resolver">The effective token environment.</param>
    /// <returns>The resolved immutable appearance.</returns>
    public ControlSurfaceStyle ResolveTokens(ThemeResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        return this with
        {
            Background = Background ?? (BackgroundToken is { } tokenBackground ? resolver.Resolve(tokenBackground) : (SRgba<float>?)null),
            BackgroundToken = null,
            HoverBackground = HoverBackground ?? (HoverBackgroundToken is { } tokenHoverBackground ? resolver.Resolve(tokenHoverBackground) : (SRgba<float>?)null),
            HoverBackgroundToken = null,
            PressedBackground = PressedBackground ?? (PressedBackgroundToken is { } tokenPressedBackground ? resolver.Resolve(tokenPressedBackground) : (SRgba<float>?)null),
            PressedBackgroundToken = null,
            SelectedBackground = SelectedBackground ?? (SelectedBackgroundToken is { } tokenSelectedBackground ? resolver.Resolve(tokenSelectedBackground) : (SRgba<float>?)null),
            SelectedBackgroundToken = null,
            DisabledBackground = DisabledBackground ?? (DisabledBackgroundToken is { } tokenDisabledBackground ? resolver.Resolve(tokenDisabledBackground) : (SRgba<float>?)null),
            DisabledBackgroundToken = null,
            BorderColor = BorderColor ?? (BorderColorToken is { } tokenBorderColor ? resolver.Resolve(tokenBorderColor) : (SRgba<float>?)null),
            BorderColorToken = null,
            CornerRadius = CornerRadius ?? (CornerRadiusToken is { } tokenCornerRadius ? resolver.Resolve(tokenCornerRadius) : (float?)null),
            CornerRadiusToken = null,
            BorderWidth = BorderWidth ?? (BorderWidthToken is { } tokenBorderWidth ? resolver.Resolve(tokenBorderWidth) : (float?)null),
            BorderWidthToken = null,
        };
    }
}

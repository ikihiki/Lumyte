using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.Controls;

/// <summary>Immutable theme-aware ToggleButton appearance; null properties inherit.</summary>
public sealed record ToggleButtonStyle : IUiComponentStyle<ToggleButtonStyle>
{
    /// <summary>Gets the shared appearance identity.</summary>
    public static ThemeKey<ToggleButtonStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local), static _ => new()
    {
        CornerRadiusToken = StandardAppearance.Radius,
        MarkSizeToken = StandardAppearance.MarkSize,
        GapToken = StandardAppearance.Gap,
        TrackColorToken = ThemeTokens.Colors.DisabledSurface,
        HoverTrackColorToken = StandardAppearance.AccentHover,
        PressedTrackColorToken = StandardAppearance.AccentPressed,
    });

    /// <summary>Gets the optional token supplying Foreground when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? ForegroundToken { get; init; }

    /// <summary>Gets the optional token supplying TrackColor when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? TrackColorToken { get; init; }

    /// <summary>Gets the optional token supplying SelectedTrackColor when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? SelectedTrackColorToken { get; init; }

    /// <summary>Gets the optional token supplying HoverTrackColor when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? HoverTrackColorToken { get; init; }

    /// <summary>Gets the optional token supplying PressedTrackColor when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? PressedTrackColorToken { get; init; }

    /// <summary>Gets the optional token supplying DisabledTrackColor when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? DisabledTrackColorToken { get; init; }

    /// <summary>Gets the optional token supplying DisabledForeground when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? DisabledForegroundToken { get; init; }

    /// <summary>Gets the optional token supplying MarkSize when no fixed value is specified.</summary>
    public ThemeToken<float>? MarkSizeToken { get; init; }

    /// <summary>Gets the optional token supplying Gap when no fixed value is specified.</summary>
    public ThemeToken<float>? GapToken { get; init; }

    /// <summary>Gets the optional token supplying CornerRadius when no fixed value is specified.</summary>
    public ThemeToken<float>? CornerRadiusToken { get; init; }

    /// <summary>Gets the optional Foreground override.</summary>
    public SRgba<float>? Foreground { get; init => field = UiStyleValues.Color(value, nameof(Foreground)); }

    /// <summary>Gets the optional TrackColor override.</summary>
    public SRgba<float>? TrackColor { get; init => field = UiStyleValues.Color(value, nameof(TrackColor)); }

    /// <summary>Gets the optional SelectedTrackColor override.</summary>
    public SRgba<float>? SelectedTrackColor { get; init => field = UiStyleValues.Color(value, nameof(SelectedTrackColor)); }

    /// <summary>Gets the optional HoverTrackColor override.</summary>
    public SRgba<float>? HoverTrackColor { get; init => field = UiStyleValues.Color(value, nameof(HoverTrackColor)); }

    /// <summary>Gets the optional PressedTrackColor override.</summary>
    public SRgba<float>? PressedTrackColor { get; init => field = UiStyleValues.Color(value, nameof(PressedTrackColor)); }

    /// <summary>Gets the optional DisabledTrackColor override.</summary>
    public SRgba<float>? DisabledTrackColor { get; init => field = UiStyleValues.Color(value, nameof(DisabledTrackColor)); }

    /// <summary>Gets the optional DisabledForeground override.</summary>
    public SRgba<float>? DisabledForeground { get; init => field = UiStyleValues.Color(value, nameof(DisabledForeground)); }

    /// <summary>Gets the optional MarkSize in logical units.</summary>
    public float? MarkSize { get; init => field = UiStyleValues.Dimension(value, nameof(MarkSize)); }

    /// <summary>Gets the optional Gap in logical units.</summary>
    public float? Gap { get; init => field = UiStyleValues.Dimension(value, nameof(Gap)); }

    /// <summary>Gets the optional CornerRadius in logical units.</summary>
    public float? CornerRadius { get; init => field = UiStyleValues.Dimension(value, nameof(CornerRadius)); }

    /// <inheritdoc/>
    public static ToggleButtonStyle CreateDefault(UiTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        return new()
        {
            Foreground = theme.Colors.OnPrimary,
            TrackColor = theme.Colors.DisabledSurface,
            SelectedTrackColor = theme.Colors.Primary,
            HoverTrackColor = theme.Colors.Outline,
            PressedTrackColor = theme.Colors.Primary,
            DisabledTrackColor = theme.Colors.DisabledSurface,
            DisabledForeground = theme.Colors.OnDisabledSurface,
            MarkSize = 18,
            Gap = 6,
            CornerRadius = 4,
        };
    }

    /// <inheritdoc/>
    public ToggleButtonStyle Overlay(ToggleButtonStyle? local) => local is null ? this : this with
    {
        Foreground = local.Foreground ?? (local.ForegroundToken is null ? Foreground : null),
        ForegroundToken = local.Foreground is not null ? null : local.ForegroundToken ?? ForegroundToken,
        TrackColor = local.TrackColor ?? (local.TrackColorToken is null ? TrackColor : null),
        TrackColorToken = local.TrackColor is not null ? null : local.TrackColorToken ?? TrackColorToken,
        SelectedTrackColor = local.SelectedTrackColor ?? (local.SelectedTrackColorToken is null ? SelectedTrackColor : null),
        SelectedTrackColorToken = local.SelectedTrackColor is not null ? null : local.SelectedTrackColorToken ?? SelectedTrackColorToken,
        HoverTrackColor = local.HoverTrackColor ?? (local.HoverTrackColorToken is null ? HoverTrackColor : null),
        HoverTrackColorToken = local.HoverTrackColor is not null ? null : local.HoverTrackColorToken ?? HoverTrackColorToken,
        PressedTrackColor = local.PressedTrackColor ?? (local.PressedTrackColorToken is null ? PressedTrackColor : null),
        PressedTrackColorToken = local.PressedTrackColor is not null ? null : local.PressedTrackColorToken ?? PressedTrackColorToken,
        DisabledTrackColor = local.DisabledTrackColor ?? (local.DisabledTrackColorToken is null ? DisabledTrackColor : null),
        DisabledTrackColorToken = local.DisabledTrackColor is not null ? null : local.DisabledTrackColorToken ?? DisabledTrackColorToken,
        DisabledForeground = local.DisabledForeground ?? (local.DisabledForegroundToken is null ? DisabledForeground : null),
        DisabledForegroundToken = local.DisabledForeground is not null ? null : local.DisabledForegroundToken ?? DisabledForegroundToken,
        MarkSize = local.MarkSize ?? (local.MarkSizeToken is null ? MarkSize : null),
        MarkSizeToken = local.MarkSize is not null ? null : local.MarkSizeToken ?? MarkSizeToken,
        Gap = local.Gap ?? (local.GapToken is null ? Gap : null),
        GapToken = local.Gap is not null ? null : local.GapToken ?? GapToken,
        CornerRadius = local.CornerRadius ?? (local.CornerRadiusToken is null ? CornerRadius : null),
        CornerRadiusToken = local.CornerRadius is not null ? null : local.CornerRadiusToken ?? CornerRadiusToken,
    };

    /// <summary>Resolves token references after all property overlays.</summary>
    /// <param name="resolver">The current token environment.</param>
    /// <returns>A concrete immutable style.</returns>
    public ToggleButtonStyle ResolveTokens(ThemeResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ToggleButtonStyle value = this with
        {
            Foreground = Foreground ?? (ForegroundToken is { } tokenForeground ? resolver.Resolve(tokenForeground) : (SRgba<float>?)null),
            ForegroundToken = null,
            TrackColor = TrackColor ?? (TrackColorToken is { } tokenTrackColor ? resolver.Resolve(tokenTrackColor) : (SRgba<float>?)null),
            TrackColorToken = null,
            SelectedTrackColor = SelectedTrackColor ?? (SelectedTrackColorToken is { } tokenSelectedTrackColor ? resolver.Resolve(tokenSelectedTrackColor) : (SRgba<float>?)null),
            SelectedTrackColorToken = null,
            HoverTrackColor = HoverTrackColor ?? (HoverTrackColorToken is { } tokenHoverTrackColor ? resolver.Resolve(tokenHoverTrackColor) : (SRgba<float>?)null),
            HoverTrackColorToken = null,
            PressedTrackColor = PressedTrackColor ?? (PressedTrackColorToken is { } tokenPressedTrackColor ? resolver.Resolve(tokenPressedTrackColor) : (SRgba<float>?)null),
            PressedTrackColorToken = null,
            DisabledTrackColor = DisabledTrackColor ?? (DisabledTrackColorToken is { } tokenDisabledTrackColor ? resolver.Resolve(tokenDisabledTrackColor) : (SRgba<float>?)null),
            DisabledTrackColorToken = null,
            DisabledForeground = DisabledForeground ?? (DisabledForegroundToken is { } tokenDisabledForeground ? resolver.Resolve(tokenDisabledForeground) : (SRgba<float>?)null),
            DisabledForegroundToken = null,
            MarkSize = MarkSize ?? (MarkSizeToken is { } tokenMarkSize ? resolver.Resolve(tokenMarkSize) : (float?)null),
            MarkSizeToken = null,
            Gap = Gap ?? (GapToken is { } tokenGap ? resolver.Resolve(tokenGap) : (float?)null),
            GapToken = null,
            CornerRadius = CornerRadius ?? (CornerRadiusToken is { } tokenCornerRadius ? resolver.Resolve(tokenCornerRadius) : (float?)null),
            CornerRadiusToken = null,
        };
        value.Validate();
        return value;
    }

    /// <inheritdoc/>
    public void Validate()
    {
        _ = UiStyleValues.Color(Foreground, nameof(Foreground));
        _ = UiStyleValues.Color(TrackColor, nameof(TrackColor));
        _ = UiStyleValues.Color(SelectedTrackColor, nameof(SelectedTrackColor));
        _ = UiStyleValues.Color(HoverTrackColor, nameof(HoverTrackColor));
        _ = UiStyleValues.Color(PressedTrackColor, nameof(PressedTrackColor));
        _ = UiStyleValues.Color(DisabledTrackColor, nameof(DisabledTrackColor));
        _ = UiStyleValues.Color(DisabledForeground, nameof(DisabledForeground));
        _ = UiStyleValues.Dimension(MarkSize, nameof(MarkSize));
        _ = UiStyleValues.Dimension(Gap, nameof(Gap));
        _ = UiStyleValues.Dimension(CornerRadius, nameof(CornerRadius));
    }
}

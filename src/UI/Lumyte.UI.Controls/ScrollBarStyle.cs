using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.Controls;

/// <summary>Immutable theme-aware ScrollBar appearance; null properties inherit.</summary>
public sealed record ScrollBarStyle : IUiComponentStyle<ScrollBarStyle>
{
    /// <summary>Gets the shared appearance identity.</summary>
    public static ThemeKey<ScrollBarStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local), static _ => new()
    {
        CornerRadiusToken = StandardAppearance.Radius,
        HoverThumbColorToken = StandardAppearance.AccentHover,
        PressedThumbColorToken = StandardAppearance.AccentPressed,
    });

    /// <summary>Gets the optional token supplying TrackColor when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? TrackColorToken { get; init; }

    /// <summary>Gets the optional token supplying ThumbColor when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? ThumbColorToken { get; init; }

    /// <summary>Gets the optional token supplying HoverThumbColor when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? HoverThumbColorToken { get; init; }

    /// <summary>Gets the optional token supplying PressedThumbColor when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? PressedThumbColorToken { get; init; }

    /// <summary>Gets the optional token supplying DisabledTrackColor when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? DisabledTrackColorToken { get; init; }

    /// <summary>Gets the optional token supplying DisabledThumbColor when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? DisabledThumbColorToken { get; init; }

    /// <summary>Gets the optional token supplying CornerRadius when no fixed value is specified.</summary>
    public ThemeToken<float>? CornerRadiusToken { get; init; }

    /// <summary>Gets the optional token supplying MinimumThumbSize when no fixed value is specified.</summary>
    public ThemeToken<float>? MinimumThumbSizeToken { get; init; }

    /// <summary>Gets the optional TrackColor override.</summary>
    public SRgba<float>? TrackColor { get; init => field = UiStyleValues.Color(value, nameof(TrackColor)); }

    /// <summary>Gets the optional ThumbColor override.</summary>
    public SRgba<float>? ThumbColor { get; init => field = UiStyleValues.Color(value, nameof(ThumbColor)); }

    /// <summary>Gets the optional HoverThumbColor override.</summary>
    public SRgba<float>? HoverThumbColor { get; init => field = UiStyleValues.Color(value, nameof(HoverThumbColor)); }

    /// <summary>Gets the optional PressedThumbColor override.</summary>
    public SRgba<float>? PressedThumbColor { get; init => field = UiStyleValues.Color(value, nameof(PressedThumbColor)); }

    /// <summary>Gets the optional DisabledTrackColor override.</summary>
    public SRgba<float>? DisabledTrackColor { get; init => field = UiStyleValues.Color(value, nameof(DisabledTrackColor)); }

    /// <summary>Gets the optional DisabledThumbColor override.</summary>
    public SRgba<float>? DisabledThumbColor { get; init => field = UiStyleValues.Color(value, nameof(DisabledThumbColor)); }

    /// <summary>Gets the optional CornerRadius in logical units.</summary>
    public float? CornerRadius { get; init => field = UiStyleValues.Dimension(value, nameof(CornerRadius)); }

    /// <summary>Gets the optional MinimumThumbSize in logical units.</summary>
    public float? MinimumThumbSize { get; init => field = UiStyleValues.Dimension(value, nameof(MinimumThumbSize)); }

    /// <inheritdoc/>
    public static ScrollBarStyle CreateDefault(UiTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        return new()
        {
            TrackColor = theme.Colors.DisabledSurface,
            ThumbColor = theme.Colors.Primary,
            HoverThumbColor = theme.Colors.Outline,
            PressedThumbColor = theme.Colors.Primary,
            DisabledTrackColor = theme.Colors.DisabledSurface,
            DisabledThumbColor = theme.Colors.OnDisabledSurface,
            CornerRadius = 0,
            MinimumThumbSize = 12,
        };
    }

    /// <inheritdoc/>
    public ScrollBarStyle Overlay(ScrollBarStyle? local) => local is null ? this : this with
    {
        TrackColor = local.TrackColor ?? (local.TrackColorToken is null ? TrackColor : null),
        TrackColorToken = local.TrackColor is not null ? null : local.TrackColorToken ?? TrackColorToken,
        ThumbColor = local.ThumbColor ?? (local.ThumbColorToken is null ? ThumbColor : null),
        ThumbColorToken = local.ThumbColor is not null ? null : local.ThumbColorToken ?? ThumbColorToken,
        HoverThumbColor = local.HoverThumbColor ?? (local.HoverThumbColorToken is null ? HoverThumbColor : null),
        HoverThumbColorToken = local.HoverThumbColor is not null ? null : local.HoverThumbColorToken ?? HoverThumbColorToken,
        PressedThumbColor = local.PressedThumbColor ?? (local.PressedThumbColorToken is null ? PressedThumbColor : null),
        PressedThumbColorToken = local.PressedThumbColor is not null ? null : local.PressedThumbColorToken ?? PressedThumbColorToken,
        DisabledTrackColor = local.DisabledTrackColor ?? (local.DisabledTrackColorToken is null ? DisabledTrackColor : null),
        DisabledTrackColorToken = local.DisabledTrackColor is not null ? null : local.DisabledTrackColorToken ?? DisabledTrackColorToken,
        DisabledThumbColor = local.DisabledThumbColor ?? (local.DisabledThumbColorToken is null ? DisabledThumbColor : null),
        DisabledThumbColorToken = local.DisabledThumbColor is not null ? null : local.DisabledThumbColorToken ?? DisabledThumbColorToken,
        CornerRadius = local.CornerRadius ?? (local.CornerRadiusToken is null ? CornerRadius : null),
        CornerRadiusToken = local.CornerRadius is not null ? null : local.CornerRadiusToken ?? CornerRadiusToken,
        MinimumThumbSize = local.MinimumThumbSize ?? (local.MinimumThumbSizeToken is null ? MinimumThumbSize : null),
        MinimumThumbSizeToken = local.MinimumThumbSize is not null ? null : local.MinimumThumbSizeToken ?? MinimumThumbSizeToken,
    };

    /// <summary>Resolves token references after all property overlays.</summary>
    /// <param name="resolver">The current token environment.</param>
    /// <returns>A concrete immutable style.</returns>
    public ScrollBarStyle ResolveTokens(ThemeResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ScrollBarStyle value = this with
        {
            TrackColor = TrackColor ?? (TrackColorToken is { } tokenTrackColor ? resolver.Resolve(tokenTrackColor) : (SRgba<float>?)null),
            TrackColorToken = null,
            ThumbColor = ThumbColor ?? (ThumbColorToken is { } tokenThumbColor ? resolver.Resolve(tokenThumbColor) : (SRgba<float>?)null),
            ThumbColorToken = null,
            HoverThumbColor = HoverThumbColor ?? (HoverThumbColorToken is { } tokenHoverThumbColor ? resolver.Resolve(tokenHoverThumbColor) : (SRgba<float>?)null),
            HoverThumbColorToken = null,
            PressedThumbColor = PressedThumbColor ?? (PressedThumbColorToken is { } tokenPressedThumbColor ? resolver.Resolve(tokenPressedThumbColor) : (SRgba<float>?)null),
            PressedThumbColorToken = null,
            DisabledTrackColor = DisabledTrackColor ?? (DisabledTrackColorToken is { } tokenDisabledTrackColor ? resolver.Resolve(tokenDisabledTrackColor) : (SRgba<float>?)null),
            DisabledTrackColorToken = null,
            DisabledThumbColor = DisabledThumbColor ?? (DisabledThumbColorToken is { } tokenDisabledThumbColor ? resolver.Resolve(tokenDisabledThumbColor) : (SRgba<float>?)null),
            DisabledThumbColorToken = null,
            CornerRadius = CornerRadius ?? (CornerRadiusToken is { } tokenCornerRadius ? resolver.Resolve(tokenCornerRadius) : (float?)null),
            CornerRadiusToken = null,
            MinimumThumbSize = MinimumThumbSize ?? (MinimumThumbSizeToken is { } tokenMinimumThumbSize ? resolver.Resolve(tokenMinimumThumbSize) : (float?)null),
            MinimumThumbSizeToken = null,
        };
        value.Validate();
        return value;
    }

    /// <inheritdoc/>
    public void Validate()
    {
        _ = UiStyleValues.Color(TrackColor, nameof(TrackColor));
        _ = UiStyleValues.Color(ThumbColor, nameof(ThumbColor));
        _ = UiStyleValues.Color(HoverThumbColor, nameof(HoverThumbColor));
        _ = UiStyleValues.Color(PressedThumbColor, nameof(PressedThumbColor));
        _ = UiStyleValues.Color(DisabledTrackColor, nameof(DisabledTrackColor));
        _ = UiStyleValues.Color(DisabledThumbColor, nameof(DisabledThumbColor));
        _ = UiStyleValues.Dimension(CornerRadius, nameof(CornerRadius));
        _ = UiStyleValues.Dimension(MinimumThumbSize, nameof(MinimumThumbSize));
    }
}

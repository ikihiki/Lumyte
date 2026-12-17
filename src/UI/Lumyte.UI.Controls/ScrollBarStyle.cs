using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.Controls;

/// <summary>Immutable theme-aware ScrollBar appearance; null properties inherit.</summary>
public sealed record ScrollBarStyle : IUiComponentStyle<ScrollBarStyle>
{
    /// <summary>Gets the shared appearance identity.</summary>
    public static ThemeKey<ScrollBarStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local));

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
        TrackColor = local.TrackColor ?? TrackColor,
        ThumbColor = local.ThumbColor ?? ThumbColor,
        HoverThumbColor = local.HoverThumbColor ?? HoverThumbColor,
        PressedThumbColor = local.PressedThumbColor ?? PressedThumbColor,
        DisabledTrackColor = local.DisabledTrackColor ?? DisabledTrackColor,
        DisabledThumbColor = local.DisabledThumbColor ?? DisabledThumbColor,
        CornerRadius = local.CornerRadius ?? CornerRadius,
        MinimumThumbSize = local.MinimumThumbSize ?? MinimumThumbSize,
    };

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

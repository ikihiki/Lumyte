using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.Controls;

/// <summary>Immutable theme-aware ToggleButton appearance; null properties inherit.</summary>
public sealed record ToggleButtonStyle : IUiComponentStyle<ToggleButtonStyle>
{
    /// <summary>Gets the shared appearance identity.</summary>
    public static ThemeKey<ToggleButtonStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local));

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
        Foreground = local.Foreground ?? Foreground,
        TrackColor = local.TrackColor ?? TrackColor,
        SelectedTrackColor = local.SelectedTrackColor ?? SelectedTrackColor,
        HoverTrackColor = local.HoverTrackColor ?? HoverTrackColor,
        PressedTrackColor = local.PressedTrackColor ?? PressedTrackColor,
        DisabledTrackColor = local.DisabledTrackColor ?? DisabledTrackColor,
        DisabledForeground = local.DisabledForeground ?? DisabledForeground,
        MarkSize = local.MarkSize ?? MarkSize,
        Gap = local.Gap ?? Gap,
        CornerRadius = local.CornerRadius ?? CornerRadius,
    };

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

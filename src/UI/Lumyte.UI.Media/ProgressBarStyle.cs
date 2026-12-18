using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.Media;

/// <summary>Immutable theme-aware ProgressBar appearance; null properties inherit.</summary>
public sealed record ProgressBarStyle : IUiComponentStyle<ProgressBarStyle>
{
    /// <summary>Gets the shared appearance identity.</summary>
    public static ThemeKey<ProgressBarStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local));

    /// <summary>Gets the optional Foreground override.</summary>
    public SRgba<float>? Foreground { get; init => field = UiStyleValues.Color(value, nameof(Foreground)); }

    /// <summary>Gets the optional Background override.</summary>
    public SRgba<float>? Background { get; init => field = UiStyleValues.Color(value, nameof(Background)); }

    /// <summary>Gets the optional CornerRadius in logical units.</summary>
    public float? CornerRadius { get; init => field = UiStyleValues.Dimension(value, nameof(CornerRadius)); }

    /// <inheritdoc/>
    public static ProgressBarStyle CreateDefault(UiTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        return new()
        {
            Foreground = theme.Colors.Primary,
            Background = theme.Colors.DisabledSurface,
            CornerRadius = 0,
        };
    }

    /// <inheritdoc/>
    public ProgressBarStyle Overlay(ProgressBarStyle? local) => local is null ? this : this with
    {
        Foreground = local.Foreground ?? Foreground,
        Background = local.Background ?? Background,
        CornerRadius = local.CornerRadius ?? CornerRadius,
    };

    /// <inheritdoc/>
    public void Validate()
    {
        _ = UiStyleValues.Color(Foreground, nameof(Foreground));
        _ = UiStyleValues.Color(Background, nameof(Background));
        _ = UiStyleValues.Dimension(CornerRadius, nameof(CornerRadius));
    }
}

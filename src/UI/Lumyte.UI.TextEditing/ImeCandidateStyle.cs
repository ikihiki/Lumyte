using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.TextEditing;

/// <summary>Immutable theme-aware ImeCandidate appearance; null properties inherit.</summary>
public sealed record ImeCandidateStyle : IUiComponentStyle<ImeCandidateStyle>
{
    /// <summary>Gets the shared appearance identity.</summary>
    public static ThemeKey<ImeCandidateStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local));

    /// <summary>Gets the optional Background override.</summary>
    public SRgba<float>? Background { get; init => field = UiStyleValues.Color(value, nameof(Background)); }

    /// <summary>Gets the optional Foreground override.</summary>
    public SRgba<float>? Foreground { get; init => field = UiStyleValues.Color(value, nameof(Foreground)); }

    /// <summary>Gets the optional SelectedBackground override.</summary>
    public SRgba<float>? SelectedBackground { get; init => field = UiStyleValues.Color(value, nameof(SelectedBackground)); }

    /// <summary>Gets the optional SelectedForeground override.</summary>
    public SRgba<float>? SelectedForeground { get; init => field = UiStyleValues.Color(value, nameof(SelectedForeground)); }

    /// <summary>Gets the optional Padding in logical units.</summary>
    public float? Padding { get; init => field = UiStyleValues.Dimension(value, nameof(Padding)); }

    /// <summary>Gets the optional RowSpacing in logical units.</summary>
    public float? RowSpacing { get; init => field = UiStyleValues.Dimension(value, nameof(RowSpacing)); }

    /// <summary>Gets the standard light appearance.</summary>
    public static ImeCandidateStyle Default { get; } = CreateDefault(StandardThemes.Light);

    /// <inheritdoc/>
    public static ImeCandidateStyle CreateDefault(UiTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        return new()
        {
            Background = theme.Colors.Surface,
            Foreground = theme.Colors.OnSurface,
            SelectedBackground = theme.Colors.Primary,
            SelectedForeground = theme.Colors.OnPrimary,
            Padding = 6,
            RowSpacing = 2,
        };
    }

    /// <inheritdoc/>
    public ImeCandidateStyle Overlay(ImeCandidateStyle? local) => local is null ? this : this with
    {
        Background = local.Background ?? Background,
        Foreground = local.Foreground ?? Foreground,
        SelectedBackground = local.SelectedBackground ?? SelectedBackground,
        SelectedForeground = local.SelectedForeground ?? SelectedForeground,
        Padding = local.Padding ?? Padding,
        RowSpacing = local.RowSpacing ?? RowSpacing,
    };

    /// <inheritdoc/>
    public void Validate()
    {
        _ = UiStyleValues.Color(Background, nameof(Background));
        _ = UiStyleValues.Color(Foreground, nameof(Foreground));
        _ = UiStyleValues.Color(SelectedBackground, nameof(SelectedBackground));
        _ = UiStyleValues.Color(SelectedForeground, nameof(SelectedForeground));
        _ = UiStyleValues.Dimension(Padding, nameof(Padding));
        _ = UiStyleValues.Dimension(RowSpacing, nameof(RowSpacing));
    }
}

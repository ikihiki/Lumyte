using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.TextEditing;

/// <summary>Immutable theme-aware ImeCandidate appearance; null properties inherit.</summary>
public sealed record ImeCandidateStyle : IUiComponentStyle<ImeCandidateStyle>
{
    /// <summary>Gets the shared appearance identity.</summary>
    public static ThemeKey<ImeCandidateStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local), static _ => new()
    {
        BackgroundToken = StandardAppearance.Raised,
        ForegroundToken = ThemeTokens.Colors.OnSurface,
        SelectedBackgroundToken = StandardAppearance.Selection,
        SelectedForegroundToken = ThemeTokens.Colors.OnSurface,
        PaddingToken = StandardAppearance.Gap,
        RowSpacing = 4,
    });

    /// <summary>Gets the optional token supplying Background when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? BackgroundToken { get; init; }

    /// <summary>Gets the optional token supplying Foreground when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? ForegroundToken { get; init; }

    /// <summary>Gets the optional token supplying SelectedBackground when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? SelectedBackgroundToken { get; init; }

    /// <summary>Gets the optional token supplying SelectedForeground when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? SelectedForegroundToken { get; init; }

    /// <summary>Gets the optional token supplying Padding when no fixed value is specified.</summary>
    public ThemeToken<float>? PaddingToken { get; init; }

    /// <summary>Gets the optional token supplying RowSpacing when no fixed value is specified.</summary>
    public ThemeToken<float>? RowSpacingToken { get; init; }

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
        Background = local.Background ?? (local.BackgroundToken is null ? Background : null),
        BackgroundToken = local.Background is not null ? null : local.BackgroundToken ?? BackgroundToken,
        Foreground = local.Foreground ?? (local.ForegroundToken is null ? Foreground : null),
        ForegroundToken = local.Foreground is not null ? null : local.ForegroundToken ?? ForegroundToken,
        SelectedBackground = local.SelectedBackground ?? (local.SelectedBackgroundToken is null ? SelectedBackground : null),
        SelectedBackgroundToken = local.SelectedBackground is not null ? null : local.SelectedBackgroundToken ?? SelectedBackgroundToken,
        SelectedForeground = local.SelectedForeground ?? (local.SelectedForegroundToken is null ? SelectedForeground : null),
        SelectedForegroundToken = local.SelectedForeground is not null ? null : local.SelectedForegroundToken ?? SelectedForegroundToken,
        Padding = local.Padding ?? (local.PaddingToken is null ? Padding : null),
        PaddingToken = local.Padding is not null ? null : local.PaddingToken ?? PaddingToken,
        RowSpacing = local.RowSpacing ?? (local.RowSpacingToken is null ? RowSpacing : null),
        RowSpacingToken = local.RowSpacing is not null ? null : local.RowSpacingToken ?? RowSpacingToken,
    };

    /// <summary>Resolves token references after all property overlays.</summary>
    /// <param name="resolver">The current token environment.</param>
    /// <returns>A concrete immutable style.</returns>
    public ImeCandidateStyle ResolveTokens(ThemeResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ImeCandidateStyle value = this with
        {
            Background = Background ?? (BackgroundToken is { } tokenBackground ? resolver.Resolve(tokenBackground) : (SRgba<float>?)null),
            BackgroundToken = null,
            Foreground = Foreground ?? (ForegroundToken is { } tokenForeground ? resolver.Resolve(tokenForeground) : (SRgba<float>?)null),
            ForegroundToken = null,
            SelectedBackground = SelectedBackground ?? (SelectedBackgroundToken is { } tokenSelectedBackground ? resolver.Resolve(tokenSelectedBackground) : (SRgba<float>?)null),
            SelectedBackgroundToken = null,
            SelectedForeground = SelectedForeground ?? (SelectedForegroundToken is { } tokenSelectedForeground ? resolver.Resolve(tokenSelectedForeground) : (SRgba<float>?)null),
            SelectedForegroundToken = null,
            Padding = Padding ?? (PaddingToken is { } tokenPadding ? resolver.Resolve(tokenPadding) : (float?)null),
            PaddingToken = null,
            RowSpacing = RowSpacing ?? (RowSpacingToken is { } tokenRowSpacing ? resolver.Resolve(tokenRowSpacing) : (float?)null),
            RowSpacingToken = null,
        };
        value.Validate();
        return value;
    }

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

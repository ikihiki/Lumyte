using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.Media;

/// <summary>Immutable theme-aware ProgressBar appearance; null properties inherit.</summary>
public sealed record ProgressBarStyle : IUiComponentStyle<ProgressBarStyle>
{
    /// <summary>Gets the shared appearance identity.</summary>
    public static ThemeKey<ProgressBarStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local), static _ => new()
    {
        CornerRadiusToken = StandardAppearance.Radius,
    });

    /// <summary>Gets the optional token supplying Foreground when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? ForegroundToken { get; init; }

    /// <summary>Gets the optional token supplying Background when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? BackgroundToken { get; init; }

    /// <summary>Gets the optional token supplying CornerRadius when no fixed value is specified.</summary>
    public ThemeToken<float>? CornerRadiusToken { get; init; }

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
        Foreground = local.Foreground ?? (local.ForegroundToken is null ? Foreground : null),
        ForegroundToken = local.Foreground is not null ? null : local.ForegroundToken ?? ForegroundToken,
        Background = local.Background ?? (local.BackgroundToken is null ? Background : null),
        BackgroundToken = local.Background is not null ? null : local.BackgroundToken ?? BackgroundToken,
        CornerRadius = local.CornerRadius ?? (local.CornerRadiusToken is null ? CornerRadius : null),
        CornerRadiusToken = local.CornerRadius is not null ? null : local.CornerRadiusToken ?? CornerRadiusToken,
    };

    /// <summary>Resolves token references after all property overlays.</summary>
    /// <param name="resolver">The current token environment.</param>
    /// <returns>A concrete immutable style.</returns>
    public ProgressBarStyle ResolveTokens(ThemeResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ProgressBarStyle value = this with
        {
            Foreground = Foreground ?? (ForegroundToken is { } tokenForeground ? resolver.Resolve(tokenForeground) : (SRgba<float>?)null),
            ForegroundToken = null,
            Background = Background ?? (BackgroundToken is { } tokenBackground ? resolver.Resolve(tokenBackground) : (SRgba<float>?)null),
            BackgroundToken = null,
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
        _ = UiStyleValues.Color(Background, nameof(Background));
        _ = UiStyleValues.Dimension(CornerRadius, nameof(CornerRadius));
    }
}

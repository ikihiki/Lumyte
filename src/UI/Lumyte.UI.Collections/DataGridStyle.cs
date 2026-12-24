using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.Collections;

/// <summary>Immutable theme-aware DataGrid appearance; null properties inherit.</summary>
public sealed record DataGridStyle : IUiComponentStyle<DataGridStyle>
{
    /// <summary>Gets the shared appearance identity.</summary>
    public static ThemeKey<DataGridStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local), static _ => new()
    {
        HeaderBackgroundToken = ThemeTokens.Colors.DisabledSurface,
        CellBackgroundToken = StandardAppearance.Raised,
        SelectedBackgroundToken = StandardAppearance.Selection,
    });

    /// <summary>Gets the optional token supplying HeaderBackground when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? HeaderBackgroundToken { get; init; }

    /// <summary>Gets the optional token supplying CellBackground when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? CellBackgroundToken { get; init; }

    /// <summary>Gets the optional token supplying SelectedBackground when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? SelectedBackgroundToken { get; init; }

    /// <summary>Gets the optional token supplying DisabledBackground when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? DisabledBackgroundToken { get; init; }

    /// <summary>Gets the optional HeaderBackground override.</summary>
    public SRgba<float>? HeaderBackground { get; init => field = UiStyleValues.Color(value, nameof(HeaderBackground)); }

    /// <summary>Gets the optional CellBackground override.</summary>
    public SRgba<float>? CellBackground { get; init => field = UiStyleValues.Color(value, nameof(CellBackground)); }

    /// <summary>Gets the optional SelectedBackground override.</summary>
    public SRgba<float>? SelectedBackground { get; init => field = UiStyleValues.Color(value, nameof(SelectedBackground)); }

    /// <summary>Gets the optional DisabledBackground override.</summary>
    public SRgba<float>? DisabledBackground { get; init => field = UiStyleValues.Color(value, nameof(DisabledBackground)); }

    /// <inheritdoc/>
    public static DataGridStyle CreateDefault(UiTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        return new()
        {
            HeaderBackground = theme.Colors.DisabledSurface,
            CellBackground = theme.Colors.Surface,
            SelectedBackground = new(theme.Colors.Primary.R, theme.Colors.Primary.G, theme.Colors.Primary.B, 0.2f),
            DisabledBackground = theme.Colors.DisabledSurface,
        };
    }

    /// <inheritdoc/>
    public DataGridStyle Overlay(DataGridStyle? local) => local is null ? this : this with
    {
        HeaderBackground = local.HeaderBackground ?? (local.HeaderBackgroundToken is null ? HeaderBackground : null),
        HeaderBackgroundToken = local.HeaderBackground is not null ? null : local.HeaderBackgroundToken ?? HeaderBackgroundToken,
        CellBackground = local.CellBackground ?? (local.CellBackgroundToken is null ? CellBackground : null),
        CellBackgroundToken = local.CellBackground is not null ? null : local.CellBackgroundToken ?? CellBackgroundToken,
        SelectedBackground = local.SelectedBackground ?? (local.SelectedBackgroundToken is null ? SelectedBackground : null),
        SelectedBackgroundToken = local.SelectedBackground is not null ? null : local.SelectedBackgroundToken ?? SelectedBackgroundToken,
        DisabledBackground = local.DisabledBackground ?? (local.DisabledBackgroundToken is null ? DisabledBackground : null),
        DisabledBackgroundToken = local.DisabledBackground is not null ? null : local.DisabledBackgroundToken ?? DisabledBackgroundToken,
    };

    /// <summary>Resolves token references after all property overlays.</summary>
    /// <param name="resolver">The current token environment.</param>
    /// <returns>A concrete immutable style.</returns>
    public DataGridStyle ResolveTokens(ThemeResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        DataGridStyle value = this with
        {
            HeaderBackground = HeaderBackground ?? (HeaderBackgroundToken is { } tokenHeaderBackground ? resolver.Resolve(tokenHeaderBackground) : (SRgba<float>?)null),
            HeaderBackgroundToken = null,
            CellBackground = CellBackground ?? (CellBackgroundToken is { } tokenCellBackground ? resolver.Resolve(tokenCellBackground) : (SRgba<float>?)null),
            CellBackgroundToken = null,
            SelectedBackground = SelectedBackground ?? (SelectedBackgroundToken is { } tokenSelectedBackground ? resolver.Resolve(tokenSelectedBackground) : (SRgba<float>?)null),
            SelectedBackgroundToken = null,
            DisabledBackground = DisabledBackground ?? (DisabledBackgroundToken is { } tokenDisabledBackground ? resolver.Resolve(tokenDisabledBackground) : (SRgba<float>?)null),
            DisabledBackgroundToken = null,
        };
        value.Validate();
        return value;
    }

    /// <inheritdoc/>
    public void Validate()
    {
        _ = UiStyleValues.Color(HeaderBackground, nameof(HeaderBackground));
        _ = UiStyleValues.Color(CellBackground, nameof(CellBackground));
        _ = UiStyleValues.Color(SelectedBackground, nameof(SelectedBackground));
        _ = UiStyleValues.Color(DisabledBackground, nameof(DisabledBackground));
    }
}

using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.Collections;

/// <summary>Immutable theme-aware CollectionItem appearance; null properties inherit.</summary>
public sealed record CollectionItemStyle : IUiComponentStyle<CollectionItemStyle>
{
    /// <summary>Gets the shared appearance identity.</summary>
    public static ThemeKey<CollectionItemStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local));

    /// <summary>Gets the optional GlyphColor override.</summary>
    public SRgba<float>? GlyphColor { get; init => field = UiStyleValues.Color(value, nameof(GlyphColor)); }

    /// <summary>Gets the optional DisabledGlyphColor override.</summary>
    public SRgba<float>? DisabledGlyphColor { get; init => field = UiStyleValues.Color(value, nameof(DisabledGlyphColor)); }

    /// <summary>Gets the optional Background override.</summary>
    public SRgba<float>? Background { get; init => field = UiStyleValues.Color(value, nameof(Background)); }

    /// <summary>Gets the optional SelectedBackground override.</summary>
    public SRgba<float>? SelectedBackground { get; init => field = UiStyleValues.Color(value, nameof(SelectedBackground)); }

    /// <summary>Gets the optional HoverBackground override.</summary>
    public SRgba<float>? HoverBackground { get; init => field = UiStyleValues.Color(value, nameof(HoverBackground)); }

    /// <summary>Gets the optional DisabledBackground override.</summary>
    public SRgba<float>? DisabledBackground { get; init => field = UiStyleValues.Color(value, nameof(DisabledBackground)); }

    /// <inheritdoc/>
    public static CollectionItemStyle CreateDefault(UiTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        return new()
        {
            GlyphColor = theme.Colors.OnSurface,
            DisabledGlyphColor = theme.Colors.OnDisabledSurface,
            Background = new(0, 0, 0, 0),
            SelectedBackground = new(theme.Colors.Primary.R, theme.Colors.Primary.G, theme.Colors.Primary.B, 0.2f),
            HoverBackground = new(theme.Colors.Primary.R, theme.Colors.Primary.G, theme.Colors.Primary.B, 0.1f),
            DisabledBackground = new(0, 0, 0, 0),
        };
    }

    /// <inheritdoc/>
    public CollectionItemStyle Overlay(CollectionItemStyle? local) => local is null ? this : this with
    {
        GlyphColor = local.GlyphColor ?? GlyphColor,
        DisabledGlyphColor = local.DisabledGlyphColor ?? DisabledGlyphColor,
        Background = local.Background ?? Background,
        SelectedBackground = local.SelectedBackground ?? SelectedBackground,
        HoverBackground = local.HoverBackground ?? HoverBackground,
        DisabledBackground = local.DisabledBackground ?? DisabledBackground,
    };

    /// <inheritdoc/>
    public void Validate()
    {
        _ = UiStyleValues.Color(GlyphColor, nameof(GlyphColor));
        _ = UiStyleValues.Color(DisabledGlyphColor, nameof(DisabledGlyphColor));
        _ = UiStyleValues.Color(Background, nameof(Background));
        _ = UiStyleValues.Color(SelectedBackground, nameof(SelectedBackground));
        _ = UiStyleValues.Color(HoverBackground, nameof(HoverBackground));
        _ = UiStyleValues.Color(DisabledBackground, nameof(DisabledBackground));
    }
}

using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.Collections;

/// <summary>Immutable theme-aware DataGrid appearance; null properties inherit.</summary>
public sealed record DataGridStyle : IUiComponentStyle<DataGridStyle>
{
    /// <summary>Gets the shared appearance identity.</summary>
    public static ThemeKey<DataGridStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local));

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
        HeaderBackground = local.HeaderBackground ?? HeaderBackground,
        CellBackground = local.CellBackground ?? CellBackground,
        SelectedBackground = local.SelectedBackground ?? SelectedBackground,
        DisabledBackground = local.DisabledBackground ?? DisabledBackground,
    };

    /// <inheritdoc/>
    public void Validate()
    {
        _ = UiStyleValues.Color(HeaderBackground, nameof(HeaderBackground));
        _ = UiStyleValues.Color(CellBackground, nameof(CellBackground));
        _ = UiStyleValues.Color(SelectedBackground, nameof(SelectedBackground));
        _ = UiStyleValues.Color(DisabledBackground, nameof(DisabledBackground));
    }
}

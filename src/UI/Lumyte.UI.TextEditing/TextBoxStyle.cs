using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.TextEditing;

/// <summary>Immutable theme-aware TextBox appearance; null properties inherit.</summary>
public sealed record TextBoxStyle : IUiComponentStyle<TextBoxStyle>
{
    /// <summary>Gets the shared appearance identity.</summary>
    public static ThemeKey<TextBoxStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local));

    /// <summary>Gets the optional SelectionBackground override.</summary>
    public SRgba<float>? SelectionBackground { get; init => field = UiStyleValues.Color(value, nameof(SelectionBackground)); }

    /// <summary>Gets the optional CaretColor override.</summary>
    public SRgba<float>? CaretColor { get; init => field = UiStyleValues.Color(value, nameof(CaretColor)); }

    /// <summary>Gets the optional CompositionUnderlineColor override.</summary>
    public SRgba<float>? CompositionUnderlineColor { get; init => field = UiStyleValues.Color(value, nameof(CompositionUnderlineColor)); }

    /// <inheritdoc/>
    public static TextBoxStyle CreateDefault(UiTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        return new()
        {
            SelectionBackground = new(theme.Colors.Primary.R, theme.Colors.Primary.G, theme.Colors.Primary.B, 0.35f),
            CaretColor = theme.Colors.OnSurface,
            CompositionUnderlineColor = theme.Colors.OnSurface,
        };
    }

    /// <inheritdoc/>
    public TextBoxStyle Overlay(TextBoxStyle? local) => local is null ? this : this with
    {
        SelectionBackground = local.SelectionBackground ?? SelectionBackground,
        CaretColor = local.CaretColor ?? CaretColor,
        CompositionUnderlineColor = local.CompositionUnderlineColor ?? CompositionUnderlineColor,
    };

    /// <inheritdoc/>
    public void Validate()
    {
        _ = UiStyleValues.Color(SelectionBackground, nameof(SelectionBackground));
        _ = UiStyleValues.Color(CaretColor, nameof(CaretColor));
        _ = UiStyleValues.Color(CompositionUnderlineColor, nameof(CompositionUnderlineColor));
    }
}

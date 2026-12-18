using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.TextEditing;

/// <summary>Immutable theme-aware TextBox appearance; null properties inherit.</summary>
public sealed record TextBoxStyle : IUiComponentStyle<TextBoxStyle>
{
    /// <summary>Gets the shared appearance identity.</summary>
    public static ThemeKey<TextBoxStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local));

    /// <summary>Gets the optional token supplying SelectionBackground when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? SelectionBackgroundToken { get; init; }

    /// <summary>Gets the optional token supplying CaretColor when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? CaretColorToken { get; init; }

    /// <summary>Gets the optional token supplying CompositionUnderlineColor when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? CompositionUnderlineColorToken { get; init; }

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
        SelectionBackground = local.SelectionBackground ?? (local.SelectionBackgroundToken is null ? SelectionBackground : null),
        SelectionBackgroundToken = local.SelectionBackground is not null ? null : local.SelectionBackgroundToken ?? SelectionBackgroundToken,
        CaretColor = local.CaretColor ?? (local.CaretColorToken is null ? CaretColor : null),
        CaretColorToken = local.CaretColor is not null ? null : local.CaretColorToken ?? CaretColorToken,
        CompositionUnderlineColor = local.CompositionUnderlineColor ?? (local.CompositionUnderlineColorToken is null ? CompositionUnderlineColor : null),
        CompositionUnderlineColorToken = local.CompositionUnderlineColor is not null ? null : local.CompositionUnderlineColorToken ?? CompositionUnderlineColorToken,
    };

    /// <summary>Resolves token references after all property overlays.</summary>
    /// <param name="resolver">The current token environment.</param>
    /// <returns>A concrete immutable style.</returns>
    public TextBoxStyle ResolveTokens(ThemeResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        TextBoxStyle value = this with
        {
            SelectionBackground = SelectionBackground ?? (SelectionBackgroundToken is { } tokenSelectionBackground ? resolver.Resolve(tokenSelectionBackground) : (SRgba<float>?)null),
            SelectionBackgroundToken = null,
            CaretColor = CaretColor ?? (CaretColorToken is { } tokenCaretColor ? resolver.Resolve(tokenCaretColor) : (SRgba<float>?)null),
            CaretColorToken = null,
            CompositionUnderlineColor = CompositionUnderlineColor ?? (CompositionUnderlineColorToken is { } tokenCompositionUnderlineColor ? resolver.Resolve(tokenCompositionUnderlineColor) : (SRgba<float>?)null),
            CompositionUnderlineColorToken = null,
        };
        value.Validate();
        return value;
    }

    /// <inheritdoc/>
    public void Validate()
    {
        _ = UiStyleValues.Color(SelectionBackground, nameof(SelectionBackground));
        _ = UiStyleValues.Color(CaretColor, nameof(CaretColor));
        _ = UiStyleValues.Color(CompositionUnderlineColor, nameof(CompositionUnderlineColor));
    }
}

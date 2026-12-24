using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.TextEditing;

/// <summary>Immutable theme-aware TextBox appearance; null properties inherit.</summary>
public sealed record TextBoxStyle : IUiComponentStyle<TextBoxStyle>
{
    /// <summary>Gets the shared appearance identity.</summary>
    public static ThemeKey<TextBoxStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local), static _ => new()
    {
        ContentPaddingHorizontalToken = StandardAppearance.InputHorizontalPadding,
        ContentPaddingVerticalToken = StandardAppearance.InputVerticalPadding,
        CenterSingleLine = true,
        BackgroundToken = StandardAppearance.Raised,
        DisabledBackgroundToken = ThemeTokens.Colors.DisabledSurface,
        BorderColorToken = ThemeTokens.Colors.Outline,
        FocusBorderColorToken = ThemeTokens.Colors.Primary,
        CornerRadiusToken = StandardAppearance.Radius,
        BorderWidth = 1,
        SelectionBackgroundToken = StandardAppearance.Selection,
        CaretColorToken = ThemeTokens.Colors.Primary,
        CompositionUnderlineColorToken = ThemeTokens.Colors.Primary,
    });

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

    /// <summary>Gets the optional Background token.</summary>
    public ThemeToken<SRgba<float>>? BackgroundToken { get; init; }

    /// <summary>Gets the optional Background override; null inherits and legacy chrome stays transparent.</summary>
    public SRgba<float>? Background { get; init => field = UiStyleValues.Color(value, nameof(Background)); }

    /// <summary>Gets the optional DisabledBackground token.</summary>
    public ThemeToken<SRgba<float>>? DisabledBackgroundToken { get; init; }

    /// <summary>Gets the optional DisabledBackground override; null inherits and legacy chrome stays transparent.</summary>
    public SRgba<float>? DisabledBackground { get; init => field = UiStyleValues.Color(value, nameof(DisabledBackground)); }

    /// <summary>Gets the optional BorderColor token.</summary>
    public ThemeToken<SRgba<float>>? BorderColorToken { get; init; }

    /// <summary>Gets the optional BorderColor override; null inherits and legacy chrome stays transparent.</summary>
    public SRgba<float>? BorderColor { get; init => field = UiStyleValues.Color(value, nameof(BorderColor)); }

    /// <summary>Gets the optional FocusBorderColor token.</summary>
    public ThemeToken<SRgba<float>>? FocusBorderColorToken { get; init; }

    /// <summary>Gets the optional FocusBorderColor override; null inherits and legacy chrome stays transparent.</summary>
    public SRgba<float>? FocusBorderColor { get; init => field = UiStyleValues.Color(value, nameof(FocusBorderColor)); }

    /// <summary>Gets the optional CornerRadius token.</summary>
    public ThemeToken<float>? CornerRadiusToken { get; init; }

    /// <summary>Gets the optional CornerRadius override; null inherits and legacy chrome stays transparent.</summary>
    public float? CornerRadius { get; init => field = UiStyleValues.Dimension(value, nameof(CornerRadius)); }

    /// <summary>Gets the optional BorderWidth token.</summary>
    public ThemeToken<float>? BorderWidthToken { get; init; }

    /// <summary>Gets the optional BorderWidth override; null inherits and legacy chrome stays transparent.</summary>
    public float? BorderWidth { get; init => field = UiStyleValues.Dimension(value, nameof(BorderWidth)); }

    /// <summary>Gets the optional ContentPaddingHorizontal token.</summary>
    public ThemeToken<float>? ContentPaddingHorizontalToken { get; init; }

    /// <summary>Gets the optional horizontal inset between the frame and text viewport.</summary>
    public float? ContentPaddingHorizontal { get; init => field = UiStyleValues.Dimension(value, nameof(ContentPaddingHorizontal)); }

    /// <summary>Gets the optional ContentPaddingVertical token.</summary>
    public ThemeToken<float>? ContentPaddingVerticalToken { get; init; }

    /// <summary>Gets the optional vertical inset between the frame and text viewport.</summary>
    public float? ContentPaddingVertical { get; init => field = UiStyleValues.Dimension(value, nameof(ContentPaddingVertical)); }

    /// <summary>Gets the optional token controlling single-line vertical centering.</summary>
    public ThemeToken<bool>? CenterSingleLineToken { get; init; }

    /// <summary>Gets a value indicating whether single-line text is vertically centered; null inherits.</summary>
    public bool? CenterSingleLine { get; init; }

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
        ContentPaddingHorizontal = local.ContentPaddingHorizontal ?? (local.ContentPaddingHorizontalToken is null ? ContentPaddingHorizontal : null),
        ContentPaddingHorizontalToken = local.ContentPaddingHorizontal is not null ? null : local.ContentPaddingHorizontalToken ?? ContentPaddingHorizontalToken,
        ContentPaddingVertical = local.ContentPaddingVertical ?? (local.ContentPaddingVerticalToken is null ? ContentPaddingVertical : null),
        ContentPaddingVerticalToken = local.ContentPaddingVertical is not null ? null : local.ContentPaddingVerticalToken ?? ContentPaddingVerticalToken,
        CenterSingleLine = local.CenterSingleLine ?? (local.CenterSingleLineToken is null ? CenterSingleLine : null),
        CenterSingleLineToken = local.CenterSingleLine is not null ? null : local.CenterSingleLineToken ?? CenterSingleLineToken,
        Background = local.Background ?? (local.BackgroundToken is null ? Background : null),
        BackgroundToken = local.Background is not null ? null : local.BackgroundToken ?? BackgroundToken,
        DisabledBackground = local.DisabledBackground ?? (local.DisabledBackgroundToken is null ? DisabledBackground : null),
        DisabledBackgroundToken = local.DisabledBackground is not null ? null : local.DisabledBackgroundToken ?? DisabledBackgroundToken,
        BorderColor = local.BorderColor ?? (local.BorderColorToken is null ? BorderColor : null),
        BorderColorToken = local.BorderColor is not null ? null : local.BorderColorToken ?? BorderColorToken,
        FocusBorderColor = local.FocusBorderColor ?? (local.FocusBorderColorToken is null ? FocusBorderColor : null),
        FocusBorderColorToken = local.FocusBorderColor is not null ? null : local.FocusBorderColorToken ?? FocusBorderColorToken,
        CornerRadius = local.CornerRadius ?? (local.CornerRadiusToken is null ? CornerRadius : null),
        CornerRadiusToken = local.CornerRadius is not null ? null : local.CornerRadiusToken ?? CornerRadiusToken,
        BorderWidth = local.BorderWidth ?? (local.BorderWidthToken is null ? BorderWidth : null),
        BorderWidthToken = local.BorderWidth is not null ? null : local.BorderWidthToken ?? BorderWidthToken,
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
            ContentPaddingHorizontal = ContentPaddingHorizontal ?? (ContentPaddingHorizontalToken is { } tokenContentPaddingHorizontal ? resolver.Resolve(tokenContentPaddingHorizontal) : (float?)null),
            ContentPaddingHorizontalToken = null,
            ContentPaddingVertical = ContentPaddingVertical ?? (ContentPaddingVerticalToken is { } tokenContentPaddingVertical ? resolver.Resolve(tokenContentPaddingVertical) : (float?)null),
            ContentPaddingVerticalToken = null,
            CenterSingleLine = CenterSingleLine ?? (CenterSingleLineToken is { } tokenCenterSingleLine ? resolver.Resolve(tokenCenterSingleLine) : (bool?)null),
            CenterSingleLineToken = null,
            Background = Background ?? (BackgroundToken is { } tokenBackground ? resolver.Resolve(tokenBackground) : (SRgba<float>?)null),
            BackgroundToken = null,
            DisabledBackground = DisabledBackground ?? (DisabledBackgroundToken is { } tokenDisabledBackground ? resolver.Resolve(tokenDisabledBackground) : (SRgba<float>?)null),
            DisabledBackgroundToken = null,
            BorderColor = BorderColor ?? (BorderColorToken is { } tokenBorderColor ? resolver.Resolve(tokenBorderColor) : (SRgba<float>?)null),
            BorderColorToken = null,
            FocusBorderColor = FocusBorderColor ?? (FocusBorderColorToken is { } tokenFocusBorderColor ? resolver.Resolve(tokenFocusBorderColor) : (SRgba<float>?)null),
            FocusBorderColorToken = null,
            CornerRadius = CornerRadius ?? (CornerRadiusToken is { } tokenCornerRadius ? resolver.Resolve(tokenCornerRadius) : (float?)null),
            CornerRadiusToken = null,
            BorderWidth = BorderWidth ?? (BorderWidthToken is { } tokenBorderWidth ? resolver.Resolve(tokenBorderWidth) : (float?)null),
            BorderWidthToken = null,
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
        _ = UiStyleValues.Dimension(ContentPaddingHorizontal, nameof(ContentPaddingHorizontal));
        _ = UiStyleValues.Dimension(ContentPaddingVertical, nameof(ContentPaddingVertical));
        _ = UiStyleValues.Color(Background, nameof(Background));
        _ = UiStyleValues.Color(DisabledBackground, nameof(DisabledBackground));
        _ = UiStyleValues.Color(BorderColor, nameof(BorderColor));
        _ = UiStyleValues.Color(FocusBorderColor, nameof(FocusBorderColor));
        _ = UiStyleValues.Dimension(CornerRadius, nameof(CornerRadius));
        _ = UiStyleValues.Dimension(BorderWidth, nameof(BorderWidth));
        _ = UiStyleValues.Color(SelectionBackground, nameof(SelectionBackground));
        _ = UiStyleValues.Color(CaretColor, nameof(CaretColor));
        _ = UiStyleValues.Color(CompositionUnderlineColor, nameof(CompositionUnderlineColor));
    }
}

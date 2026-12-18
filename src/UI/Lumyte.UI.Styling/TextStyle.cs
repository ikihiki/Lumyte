using Lumyte.Mathematics.Colors;

namespace Lumyte.UI.Styling;

/// <summary>Immutable, resource-free typography overrides; null properties inherit.</summary>
public sealed record TextStyle
{
    /// <summary>Gets the optional token supplying Foreground when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? ForegroundToken { get; init; }

    /// <summary>Gets the optional token supplying FontFamily when no fixed value is specified.</summary>
    public ThemeToken<string>? FontFamilyToken { get; init; }

    /// <summary>Gets the optional token supplying FontSize when no fixed value is specified.</summary>
    public ThemeToken<float>? FontSizeToken { get; init; }

    /// <summary>Gets the optional token supplying FontWeight when no fixed value is specified.</summary>
    public ThemeToken<float>? FontWeightToken { get; init; }

    /// <summary>Gets the optional token supplying Italic when no fixed value is specified.</summary>
    public ThemeToken<bool>? ItalicToken { get; init; }

    /// <summary>Gets the optional token supplying LineHeight when no fixed value is specified.</summary>
    public ThemeToken<float>? LineHeightToken { get; init; }

    /// <summary>Gets the optional token supplying LetterSpacing when no fixed value is specified.</summary>
    public ThemeToken<float>? LetterSpacingToken { get; init; }

    /// <summary>Gets the optional foreground color; null inherits the enclosing value.</summary>
    public SRgba<float>? Foreground { get; init => field = UiStyleValues.Color(value, nameof(Foreground)); }

    /// <summary>Gets the registered family name; null uses the host's family selection.</summary>
    public string? FontFamily { get; init; }

    /// <summary>Gets the logical em size.</summary>
    public float? FontSize { get; init; }

    /// <summary>Gets the font weight between one and one thousand.</summary>
    public float? FontWeight { get; init; }

    /// <summary>Gets the italic selection.</summary>
    public bool? Italic { get; init; }

    /// <summary>Gets the line-height multiplier.</summary>
    public float? LineHeight { get; init; }

    /// <summary>Gets the signed logical letter spacing.</summary>
    public float? LetterSpacing { get; init; }

    /// <summary>Resolves inherited text values against the current token environment.</summary>
    /// <param name="theme">The nearest theme.</param>
    /// <param name="scoped">The folded style.</param>
    /// <returns>Validated typography without unresolved references.</returns>
    public static TextStyle Resolve(UiTheme theme, UiStyle scoped)
    {
        var resolver = new ThemeResolver(theme, scoped);
        return (ThemeTypography.Default.Body with { Foreground = resolver.Resolve(ThemeTokens.Colors.OnSurface) })
            .Overlay(theme.Typography.Body).Overlay(scoped.Text).ResolveTokens(resolver);
    }

    /// <summary>Overlays specified values without changing this snapshot.</summary>
    /// <param name="other">The more local overrides.</param>
    /// <returns>The merged immutable value.</returns>
    public TextStyle Overlay(TextStyle other)
    {
        ArgumentNullException.ThrowIfNull(other);
        other.Validate();
        return new()
        {
            Foreground = other.Foreground ?? (other.ForegroundToken is null ? Foreground : null),
            ForegroundToken = other.Foreground is not null ? null : other.ForegroundToken ?? ForegroundToken,
            FontFamily = other.FontFamily ?? (other.FontFamilyToken is null ? FontFamily : null),
            FontFamilyToken = other.FontFamily is not null ? null : other.FontFamilyToken ?? FontFamilyToken,
            FontSize = other.FontSize ?? (other.FontSizeToken is null ? FontSize : null),
            FontSizeToken = other.FontSize is not null ? null : other.FontSizeToken ?? FontSizeToken,
            FontWeight = other.FontWeight ?? (other.FontWeightToken is null ? FontWeight : null),
            FontWeightToken = other.FontWeight is not null ? null : other.FontWeightToken ?? FontWeightToken,
            Italic = other.Italic ?? (other.ItalicToken is null ? Italic : null),
            ItalicToken = other.Italic is not null ? null : other.ItalicToken ?? ItalicToken,
            LineHeight = other.LineHeight ?? (other.LineHeightToken is null ? LineHeight : null),
            LineHeightToken = other.LineHeight is not null ? null : other.LineHeightToken ?? LineHeightToken,
            LetterSpacing = other.LetterSpacing ?? (other.LetterSpacingToken is null ? LetterSpacing : null),
            LetterSpacingToken = other.LetterSpacing is not null ? null : other.LetterSpacingToken ?? LetterSpacingToken,
        };
    }

    /// <summary>Resolves token references after all property overlays.</summary>
    /// <param name="resolver">The current token environment.</param>
    /// <returns>A concrete immutable style.</returns>
    public TextStyle ResolveTokens(ThemeResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        TextStyle value = this with
        {
            Foreground = Foreground ?? (ForegroundToken is { } tokenForeground ? resolver.Resolve(tokenForeground) : (SRgba<float>?)null),
            ForegroundToken = null,
            FontFamily = FontFamily ?? (FontFamilyToken is { } tokenFontFamily ? resolver.Resolve(tokenFontFamily) : (string?)null),
            FontFamilyToken = null,
            FontSize = FontSize ?? (FontSizeToken is { } tokenFontSize ? resolver.Resolve(tokenFontSize) : (float?)null),
            FontSizeToken = null,
            FontWeight = FontWeight ?? (FontWeightToken is { } tokenFontWeight ? resolver.Resolve(tokenFontWeight) : (float?)null),
            FontWeightToken = null,
            Italic = Italic ?? (ItalicToken is { } tokenItalic ? resolver.Resolve(tokenItalic) : (bool?)null),
            ItalicToken = null,
            LineHeight = LineHeight ?? (LineHeightToken is { } tokenLineHeight ? resolver.Resolve(tokenLineHeight) : (float?)null),
            LineHeightToken = null,
            LetterSpacing = LetterSpacing ?? (LetterSpacingToken is { } tokenLetterSpacing ? resolver.Resolve(tokenLetterSpacing) : (float?)null),
            LetterSpacingToken = null,
        };
        value.Validate();
        return value;
    }

    /// <summary>Rejects invalid typography before adopting a theme or scope.</summary>
    public void Validate()
    {
        if (FontFamily is not null && string.IsNullOrWhiteSpace(FontFamily))
        {
            throw new ArgumentException("Font family names must not be empty.", nameof(FontFamily));
        }

        if ((FontSize is { } size && (!float.IsFinite(size) || size <= 0))
            || (FontWeight is { } weight && (!float.IsFinite(weight) || weight < 1 || weight > 1000))
            || (LineHeight is { } height && (!float.IsFinite(height) || height <= 0))
            || (LetterSpacing is { } spacing && (!float.IsFinite(spacing) || Math.Abs(spacing) > 1024)))
        {
            throw new ArgumentOutOfRangeException(nameof(TextStyle));
        }
    }
}

using Lumyte.Mathematics.Colors;

namespace Lumyte.UI.Styling;

/// <summary>Immutable, resource-free typography overrides; null properties inherit.</summary>
public sealed record TextStyle
{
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

    /// <summary>Overlays specified values without changing this snapshot.</summary>
    /// <param name="other">The more local overrides.</param>
    /// <returns>The merged immutable value.</returns>
    public TextStyle Overlay(TextStyle other)
    {
        ArgumentNullException.ThrowIfNull(other);
        other.Validate();
        return new()
        {
            Foreground = other.Foreground ?? Foreground,
            FontFamily = other.FontFamily ?? FontFamily,
            FontSize = other.FontSize ?? FontSize,
            FontWeight = other.FontWeight ?? FontWeight,
            Italic = other.Italic ?? Italic,
            LineHeight = other.LineHeight ?? LineHeight,
            LetterSpacing = other.LetterSpacing ?? LetterSpacing,
        };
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

namespace Lumyte.UI.Styling;

/// <summary>Immutable semantic typography; no font engines or rendering resources are owned.</summary>
public sealed record ThemeTypography
{
    /// <summary>Gets the standard typography values.</summary>
    public static ThemeTypography Default { get; } = new();

    /// <summary>Gets the default text and editor typography.</summary>
    public TextStyle Body { get; init; } = new() { FontSizeToken = ThemeTokens.Typography.FontSize, FontWeightToken = ThemeTokens.Typography.FontWeight, ItalicToken = ThemeTokens.Typography.Italic, LineHeightToken = ThemeTokens.Typography.LineHeight, LetterSpacingToken = ThemeTokens.Typography.LetterSpacing };

    /// <summary>Gets the heading typography.</summary>
    public TextStyle Heading { get; init; } = new() { FontSize = 24, FontWeight = 600, LineHeight = 1.2f };

    /// <summary>Gets the label typography.</summary>
    public TextStyle Label { get; init; } = new() { FontSize = 14, FontWeight = 500, LineHeight = 1.2f };

    /// <summary>Validates every semantic typography entry.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Body);
        ArgumentNullException.ThrowIfNull(Heading);
        ArgumentNullException.ThrowIfNull(Label);
        Body.Validate();
        Heading.Validate();
        Label.Validate();
    }
}

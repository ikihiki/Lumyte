namespace Lumyte.UI.Styling;

/// <summary>Identifies inherited resource-free text style overrides.</summary>
public static class UiTypographyContext
{
    /// <summary>Gets the typography override identity.</summary>
    public static UiContextKey<TextStyle> Style { get; } = new();
}

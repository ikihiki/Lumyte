namespace Lumyte.UI.Styling;

/// <summary>Identifies inherited general style overrides independently of host services.</summary>
public static class UiStyleContext
{
    /// <summary>Gets the general style scope identity.</summary>
    public static UiContextKey<UiStyle> Style { get; } = new();

    /// <summary>Provides validated general style values to a fresh subtree.</summary>
    /// <param name="style">The immutable local style.</param>
    /// <param name="content">The fresh subtree.</param>
    /// <returns>The same declaration with no wrapper node.</returns>
    public static Widget Provide(UiStyle style, Widget content)
    {
        ArgumentNullException.ThrowIfNull(style);
        style.Validate();
        return CoreCompose.Provide(Style, style, content);
    }
}

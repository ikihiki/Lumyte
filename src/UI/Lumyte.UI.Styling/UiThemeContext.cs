namespace Lumyte.UI.Styling;

/// <summary>Connects immutable themes to the existing subtree context mechanism.</summary>
public static class UiThemeContext
{
    /// <summary>Gets the theme context identity shared by standard and custom components.</summary>
    public static UiContextKey<UiTheme> Theme { get; } = new();

    /// <summary>Provides a theme to a fresh subtree without adding a layout node.</summary>
    /// <param name="theme">The immutable theme.</param>
    /// <param name="content">The fresh subtree.</param>
    /// <returns>The same declaration with its scoped theme.</returns>
    public static Widget Provide(UiTheme theme, Widget content)
    {
        ArgumentNullException.ThrowIfNull(theme);
        return CoreCompose.Provide(Theme, theme, content);
    }
}

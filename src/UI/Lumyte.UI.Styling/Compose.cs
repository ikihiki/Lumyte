namespace Lumyte.UI.Styling;

/// <summary>Provides standard styling scope construction.</summary>
public static partial class Compose
{
    /// <summary>Begins a theme scope without adding a widget or element.</summary>
    /// <param name="theme">The immutable theme snapshot.</param>
    /// <returns>A single-content scope builder.</returns>
    public static ThemeScope Theme(UiTheme theme) => new(theme);

    /// <summary>Attaches the selected theme to one subtree.</summary>
    /// <param name="theme">The immutable theme snapshot.</param>
    public readonly struct ThemeScope(UiTheme theme)
    {
        /// <summary>Provides the theme to a fresh subtree.</summary>
        /// <param name="content">The subtree.</param>
        /// <returns>The annotated subtree with no wrapper.</returns>
        public Widget this[Widget content] => UiThemeContext.Provide(theme, content);
    }
}

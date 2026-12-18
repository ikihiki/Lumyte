namespace Lumyte.UI.Styling;

/// <summary>Defines immutable appearance values and their theme-based defaults.</summary>
/// <typeparam name="T">The concrete appearance record.</typeparam>
public interface IUiComponentStyle<T>
    where T : class, IUiComponentStyle<T>, new()
{
    /// <summary>Gets the shared component identity.</summary>
    static abstract ThemeKey<T> ThemeKey { get; }

    /// <summary>Creates resolved defaults from semantic theme tokens.</summary>
    /// <param name="theme">The selected theme.</param>
    /// <returns>The default appearance.</returns>
    static abstract T CreateDefault(UiTheme theme);

    /// <summary>Overlays specified local values.</summary>
    /// <param name="local">The optional local patch.</param>
    /// <returns>The merged appearance.</returns>
    T Overlay(T? local);

    /// <summary>Validates values before adoption.</summary>
    void Validate();

    /// <summary>Resolves references in the merged style.</summary>
    /// <param name="resolver">The token environment.</param>
    /// <returns>A concrete style.</returns>
    T ResolveTokens(ThemeResolver resolver) => (T)this;
}

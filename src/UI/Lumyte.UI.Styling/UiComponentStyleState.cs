namespace Lumyte.UI.Styling;

/// <summary>Stages immutable appearances without changing input or resource ownership.</summary>
/// <typeparam name="T">The component appearance.</typeparam>
public sealed class UiComponentStyleState<T>
    where T : class, IUiComponentStyle<T>, new()
{
    /// <summary>Gets the last adopted appearance.</summary>
    public T Value { get; private set; } = T.CreateDefault(StandardThemes.Light);

    /// <summary>Resolves the same appearance for proposed layout and committed drawing.</summary>
    /// <param name="theme">The nearest theme.</param>
    /// <param name="scoped">The folded scope patch.</param>
    /// <param name="local">The component patch.</param>
    /// <returns>A validated immutable appearance.</returns>
    public static T Resolve(UiTheme theme, UiStyle scoped, T? local = null)
    {
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(scoped);
        var resolver = new ThemeResolver(theme, scoped);
        T value = T.CreateDefault(resolver.ResolveTheme()).Overlay(theme.Get(T.ThemeKey, new T()))
            .Overlay(scoped.Get(T.ThemeKey, new T())).Overlay(local).ResolveTokens(resolver);
        value.Validate();
        return value;
    }

    /// <summary>Resolves defaults, theme, scoped overrides and an explicit local patch.</summary>
    /// <param name="context">The proposed element environment.</param>
    /// <param name="local">The explicit component patch.</param>
    /// <param name="invalidate">Invalidates affected layout and drawing after adoption.</param>
    /// <returns>The adoption callback, or null for equal values.</returns>
    public Action? Prepare(UiElementUpdateContext context, T? local, Action invalidate)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(invalidate);
        UiTheme theme = context.ReadContext(UiThemeContext.Theme, StandardThemes.Light);
        UiStyle scoped = context.ReadContext(UiStyleContext.Style, UiStyle.Empty, static (parent, inner) => parent.Overlay(inner));
        T value = Resolve(theme, scoped, local);
        return Equals(Value, value) ? null : () =>
        {
            Value = value;
            invalidate();
        };
    }
}

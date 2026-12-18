namespace Lumyte.UI.Styling;

/// <summary>Resolves one immutable environment with cycle diagnostics and per-resolution caching.</summary>
public sealed class ThemeResolver
{
    private readonly UiTheme _theme;
    private readonly UiStyle _style;
    private readonly Dictionary<object, object> _cache = new();
    private readonly List<object> _path = new();
    private readonly List<string> _names = new();

    /// <summary>Initializes a new instance of the <see cref="ThemeResolver"/> class.</summary>
    /// <param name="theme">The selected theme.</param>
    /// <param name="style">The folded local token overrides.</param>
    public ThemeResolver(UiTheme theme, UiStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(theme);
        _theme = theme;
        _style = style ?? UiStyle.Empty;
    }

    /// <summary>Gets a semantic color snapshot resolved in this environment.</summary>
    /// <returns>The effective theme used for component defaults.</returns>
    public UiTheme ResolveTheme() => _theme.WithTokenOverrides(_style);

    /// <summary>Resolves semantic colors without changing the stored bindings.</summary>
    /// <returns>The effective semantic colors.</returns>
    public ThemeColors ResolveColors()
    {
        var colors = new ThemeColors(
            Resolve(ThemeTokens.Colors.Surface),
            Resolve(ThemeTokens.Colors.OnSurface),
            Resolve(ThemeTokens.Colors.Primary),
            Resolve(ThemeTokens.Colors.OnPrimary),
            Resolve(ThemeTokens.Colors.Outline),
            Resolve(ThemeTokens.Colors.DisabledSurface),
            Resolve(ThemeTokens.Colors.OnDisabledSurface));
        colors.Validate();
        return colors;
    }

    /// <summary>Resolves a token or fails with its full reference path.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="token">The requested identity.</param>
    /// <returns>The final value.</returns>
    public T Resolve<T>(ThemeToken<T> token)
    {
        ArgumentNullException.ThrowIfNull(token);
        if (_cache.TryGetValue(token, out object? cached))
        {
            return (T)cached;
        }

        if (_path.Contains(token))
        {
            throw new InvalidOperationException("Cyclic theme token: " + string.Join(" -> ", _names.Append(token.Name)));
        }

        _path.Add(token);
        _names.Add(token.Name);
        try
        {
            ThemeValue<T>? binding = _style.FindToken(token) ?? _theme.FindToken(token);
            T value = binding is null ? _theme.DefaultToken(token, string.Join(" -> ", _names)) : binding.Resolve(this);
            _cache[token] = value!;
            return value;
        }
        finally
        {
            _path.RemoveAt(_path.Count - 1);
            _names.RemoveAt(_names.Count - 1);
        }
    }
}

namespace Lumyte.UI.Styling;

/// <summary>Immutable theme values; entries never own widgets, elements or rendering resources.</summary>
public sealed record UiTheme
{
    private readonly IReadOnlyDictionary<object, object> _tokens = new Dictionary<object, object>();
    private readonly IReadOnlyDictionary<object, object?> _styles = new Dictionary<object, object?>();
    private ThemeColors _colors = null!;
    private ThemeTypography _typography = ThemeTypography.Default;

    /// <summary>Initializes a new instance of the <see cref="UiTheme"/> class.</summary>
    /// <param name="colors">The semantic color tokens.</param>
    public UiTheme(ThemeColors colors)
    {
        ArgumentNullException.ThrowIfNull(colors);
        Colors = colors;
    }

    private UiTheme(UiTheme source)
    {
        _colors = source._colors;
        _typography = source._typography;
        _styles = source._styles;
        _tokens = source._tokens;
    }

    private UiTheme(ThemeColors colors, ThemeTypography typography, IReadOnlyDictionary<object, object?> styles, IReadOnlyDictionary<object, object> tokens)
    {
        Colors = colors;
        Typography = typography;
        _styles = styles;
        _tokens = tokens;
    }

    /// <summary>Gets the immutable semantic colors.</summary>
    public ThemeColors Colors
    {
        get => new ThemeResolver(this).ResolveColors();
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            value.Validate();
            _colors = value;
        }
    }

    /// <summary>Gets resource-free semantic font settings.</summary>
    public ThemeTypography Typography
    {
        get => _typography;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            value.Validate();
            _typography = value;
        }
    }

    /// <summary>Returns a new theme with one typed component value.</summary>
    /// <typeparam name="T">The immutable style type.</typeparam>
    /// <param name="key">The style identity.</param>
    /// <param name="value">The immutable value; no ownership is transferred.</param>
    /// <returns>An independent theme snapshot.</returns>
    public UiTheme With<T>(ThemeKey<T> key, T value)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(value);
        return new UiTheme(_colors, Typography, new Dictionary<object, object?>(_styles) { [key] = value }, _tokens);
    }

    /// <summary>Reads a component value or the caller's explicit fallback.</summary>
    /// <typeparam name="T">The immutable style type.</typeparam>
    /// <param name="key">The style identity.</param>
    /// <param name="fallback">The value used for an unregistered key.</param>
    /// <returns>The registered value or fallback.</returns>
    public T Get<T>(ThemeKey<T> key, T fallback)
    {
        ArgumentNullException.ThrowIfNull(key);
        return key.StandardValue(this, _styles.TryGetValue(key, out object? value) ? (T)value! : fallback);
    }

    /// <summary>Returns a snapshot with a fixed token value.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="token">The identity.</param>
    /// <param name="value">The immutable value.</param>
    /// <returns>A new snapshot.</returns>
    public UiTheme With<T>(ThemeToken<T> token, T value) => With(token, ThemeValue<T>.Fixed(value));

    /// <summary>Returns a snapshot with a fixed value or alias binding.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="token">The identity.</param>
    /// <param name="value">The binding.</param>
    /// <returns>A new snapshot.</returns>
    public UiTheme With<T>(ThemeToken<T> token, ThemeValue<T> value)
    {
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(value);
        return new UiTheme(_colors, Typography, _styles, new Dictionary<object, object>(_tokens) { [token] = value });
    }

    internal UiTheme WithTokenOverrides(UiStyle style)
    {
        if (style.TokenEntries.Count == 0)
        {
            return this;
        }

        var tokens = new Dictionary<object, object>(_tokens);
        foreach (KeyValuePair<object, object> pair in style.TokenEntries)
        {
            tokens[pair.Key] = pair.Value;
        }

        return new(_colors, Typography, _styles, tokens);
    }

    internal ThemeValue<T>? FindToken<T>(ThemeToken<T> token) => _tokens.TryGetValue(token, out object? value) ? (ThemeValue<T>)value : null;

    internal T DefaultToken<T>(ThemeToken<T> token, string path)
    {
        if (ReferenceEquals(token, ThemeTokens.Colors.Surface))
        {
            return (T)(object)_colors.Surface;
        }

        if (ReferenceEquals(token, ThemeTokens.Colors.OnSurface))
        {
            return (T)(object)_colors.OnSurface;
        }

        if (ReferenceEquals(token, ThemeTokens.Colors.Primary))
        {
            return (T)(object)_colors.Primary;
        }

        if (ReferenceEquals(token, ThemeTokens.Colors.OnPrimary))
        {
            return (T)(object)_colors.OnPrimary;
        }

        if (ReferenceEquals(token, ThemeTokens.Colors.Outline))
        {
            return (T)(object)_colors.Outline;
        }

        if (ReferenceEquals(token, ThemeTokens.Colors.DisabledSurface))
        {
            return (T)(object)_colors.DisabledSurface;
        }

        if (ReferenceEquals(token, ThemeTokens.Colors.OnDisabledSurface))
        {
            return (T)(object)_colors.OnDisabledSurface;
        }

        if (ReferenceEquals(token, ThemeTokens.Typography.FontSize))
        {
            return (T)(object)16f;
        }

        if (ReferenceEquals(token, ThemeTokens.Typography.FontWeight))
        {
            return (T)(object)400f;
        }

        if (ReferenceEquals(token, ThemeTokens.Typography.Italic))
        {
            return (T)(object)false;
        }

        if (ReferenceEquals(token, ThemeTokens.Typography.LineHeight))
        {
            return (T)(object)1.2f;
        }

        if (ReferenceEquals(token, ThemeTokens.Typography.LetterSpacing))
        {
            return (T)(object)0f;
        }

        throw new InvalidOperationException("Unregistered theme token: " + path);
    }
}

namespace Lumyte.UI.Styling;

/// <summary>Immutable theme values; entries never own widgets, elements or rendering resources.</summary>
public sealed record UiTheme
{
    private readonly IReadOnlyDictionary<object, object?> _styles = new Dictionary<object, object?>();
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
        Colors = source.Colors;
        _typography = source._typography;
        _styles = source._styles;
    }

    private UiTheme(ThemeColors colors, ThemeTypography typography, IReadOnlyDictionary<object, object?> styles)
    {
        Colors = colors;
        Typography = typography;
        _styles = styles;
    }

    /// <summary>Gets the immutable semantic colors.</summary>
    public ThemeColors Colors
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            value.Validate();
            field = value;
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
        return new UiTheme(Colors, Typography, new Dictionary<object, object?>(_styles) { [key] = value });
    }

    /// <summary>Reads a component value or the caller's explicit fallback.</summary>
    /// <typeparam name="T">The immutable style type.</typeparam>
    /// <param name="key">The style identity.</param>
    /// <param name="fallback">The value used for an unregistered key.</param>
    /// <returns>The registered value or fallback.</returns>
    public T Get<T>(ThemeKey<T> key, T fallback)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _styles.TryGetValue(key, out object? value) ? (T)value! : fallback;
    }
}

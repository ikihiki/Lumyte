namespace Lumyte.UI.Styling;

/// <summary>Identifies an immutable component style without a string registry.</summary>
/// <typeparam name="T">The style value type.</typeparam>
public sealed class ThemeKey<T>
{
    private readonly Func<T, T, T>? _overlay;
    private readonly Func<UiTheme, T>? _standardDefault;

    /// <summary>Initializes a new instance of the <see cref="ThemeKey{T}"/> class with replacement inheritance.</summary>
    public ThemeKey()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ThemeKey{T}"/> class with property-wise inheritance.</summary>
    /// <param name="overlay">Combines inherited and local immutable values.</param>
    public ThemeKey(Func<T, T, T> overlay)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        _overlay = overlay;
    }

    /// <summary>Initializes a new instance of the <see cref="ThemeKey{T}"/> class with a lazy standard-theme recipe.</summary>
    /// <param name="overlay">Combines inherited and local values.</param>
    /// <param name="standardDefault">Builds the resource-free standard recipe.</param>
    public ThemeKey(Func<T, T, T> overlay, Func<UiTheme, T> standardDefault)
        : this(overlay)
    {
        ArgumentNullException.ThrowIfNull(standardDefault);
        _standardDefault = standardDefault;
    }

    internal T StandardValue(UiTheme theme, T value) => _standardDefault is not null && theme.FindToken(StandardAppearance.Enabled) is not null
        ? Overlay(_standardDefault(theme), value) : value;

    internal T Overlay(T inherited, T local) => _overlay is null ? local : _overlay(inherited, local);
}

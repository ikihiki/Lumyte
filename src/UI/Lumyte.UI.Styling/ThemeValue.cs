namespace Lumyte.UI.Styling;

/// <summary>Stores either a fixed value or a typed token alias.</summary>
/// <typeparam name="T">The value type.</typeparam>
public sealed record ThemeValue<T>
{
    private readonly T? _value;
    private readonly ThemeToken<T>? _token;

    private ThemeValue(T value)
    {
        _value = value;
    }

    private ThemeValue(ThemeToken<T> token)
    {
        _token = token;
    }

    /// <summary>Creates a fixed value.</summary>
    /// <param name="value">The immutable value.</param>
    /// <returns>The fixed binding.</returns>
    public static ThemeValue<T> Fixed(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(value);
    }

    /// <summary>Creates an alias.</summary>
    /// <param name="token">The referenced token.</param>
    /// <returns>The alias binding.</returns>
    public static ThemeValue<T> Reference(ThemeToken<T> token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return new(token);
    }

    internal T Resolve(ThemeResolver resolver) => _token is null ? _value! : resolver.Resolve(_token);
}

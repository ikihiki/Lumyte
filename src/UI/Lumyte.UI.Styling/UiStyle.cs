namespace Lumyte.UI.Styling;

/// <summary>Immutable local typography and typed component overrides; no resources are owned.</summary>
public sealed record UiStyle
{
    private readonly IReadOnlyDictionary<object, object> _tokens = new Dictionary<object, object>();
    private readonly IReadOnlyDictionary<object, IEntry> _entries = new Dictionary<object, IEntry>();

    /// <summary>Initializes a new instance of the <see cref="UiStyle"/> class.</summary>
    public UiStyle()
    {
    }

    private UiStyle(TextStyle text, IReadOnlyDictionary<object, IEntry> entries, IReadOnlyDictionary<object, object> tokens)
    {
        Text = text;
        _entries = entries;
        _tokens = tokens;
    }

    /// <summary>Combines two type-matched style entries.</summary>
    private interface IEntry
    {
        /// <summary>Combines an inherited and local immutable entry.</summary>
        /// <param name="local">The inner override.</param>
        /// <returns>The merged entry.</returns>
        IEntry Overlay(IEntry local);
    }

    /// <summary>Gets an empty immutable style.</summary>
    public static UiStyle Empty { get; } = new();

    /// <summary>Gets local text overrides shared by display and editing components.</summary>
    public TextStyle Text { get; init; } = new();

    internal IReadOnlyDictionary<object, object> TokenEntries => _tokens;

    /// <summary>Compares local values independently of dictionary allocation or insertion order.</summary>
    /// <param name="other">The other immutable style.</param>
    /// <returns>Whether all text and component overrides are equal.</returns>
    public bool Equals(UiStyle? other) => other is not null && _tokens.Count == other._tokens.Count
        && _tokens.All(pair => other._tokens.TryGetValue(pair.Key, out object? value) && Equals(pair.Value, value)) && Text == other.Text
        && _entries.Count == other._entries.Count
        && _entries.All(pair => other._entries.TryGetValue(pair.Key, out IEntry? value) && Equals(pair.Value, value));

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        int hash = Text.GetHashCode();
        foreach (KeyValuePair<object, object> token in _tokens)
        {
            hash ^= HashCode.Combine(token.Key, token.Value);
        }

        foreach (KeyValuePair<object, IEntry> entry in _entries)
        {
            hash ^= HashCode.Combine(entry.Key, entry.Value);
        }

        return hash;
    }

    /// <summary>Returns a new style with one typed component override.</summary>
    /// <typeparam name="T">The immutable component style type.</typeparam>
    /// <param name="key">The style identity and merge policy.</param>
    /// <param name="value">The local immutable value.</param>
    /// <returns>A new style snapshot.</returns>
    public UiStyle With<T>(ThemeKey<T> key, T value)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(value);
        return new(Text, new Dictionary<object, IEntry>(_entries) { [key] = new Entry<T>(key, value) }, _tokens);
    }

    /// <summary>Gets a typed component override or a fallback.</summary>
    /// <typeparam name="T">The immutable component style type.</typeparam>
    /// <param name="key">The style identity.</param>
    /// <param name="fallback">The unprovided value.</param>
    /// <returns>The configured value or fallback.</returns>
    public T Get<T>(ThemeKey<T> key, T fallback)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _entries.TryGetValue(key, out IEntry? entry) ? ((Entry<T>)entry).Value : fallback;
    }

    /// <summary>Overlays a more local style using each component key's merge policy.</summary>
    /// <param name="local">The inner immutable style.</param>
    /// <returns>The combined immutable snapshot.</returns>
    public UiStyle Overlay(UiStyle local)
    {
        ArgumentNullException.ThrowIfNull(local);
        local.Validate();
        var entries = new Dictionary<object, IEntry>(_entries);
        foreach (KeyValuePair<object, IEntry> pair in local._entries)
        {
            entries[pair.Key] = entries.TryGetValue(pair.Key, out IEntry? inherited) ? inherited.Overlay(pair.Value) : pair.Value;
        }

        var tokens = new Dictionary<object, object>(_tokens);
        foreach (KeyValuePair<object, object> token in local._tokens)
        {
            tokens[token.Key] = token.Value;
        }

        return new(Text.Overlay(local.Text), entries, tokens);
    }

    /// <summary>Validates local resource-free values before scope adoption.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Text);
        Text.Validate();
    }

    /// <summary>Returns a snapshot with a fixed token value.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="token">The identity.</param>
    /// <param name="value">The immutable value.</param>
    /// <returns>A new snapshot.</returns>
    public UiStyle With<T>(ThemeToken<T> token, T value) => With(token, ThemeValue<T>.Fixed(value));

    /// <summary>Returns a snapshot with a fixed value or alias binding.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="token">The identity.</param>
    /// <param name="value">The binding.</param>
    /// <returns>A new snapshot.</returns>
    public UiStyle With<T>(ThemeToken<T> token, ThemeValue<T> value)
    {
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(value);
        return new UiStyle(Text, _entries, new Dictionary<object, object>(_tokens) { [token] = value });
    }

    internal ThemeValue<T>? FindToken<T>(ThemeToken<T> token) => _tokens.TryGetValue(token, out object? value) ? (ThemeValue<T>)value : null;

    private sealed record Entry<T>(ThemeKey<T> Key, T Value) : IEntry
    {
        public IEntry Overlay(IEntry local) => new Entry<T>(Key, Key.Overlay(Value, ((Entry<T>)local).Value));
    }
}

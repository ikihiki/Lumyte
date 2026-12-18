namespace Lumyte.UI.Styling;

/// <summary>Identifies a typed, resource-free theme value; names are diagnostic, not identities.</summary>
/// <typeparam name="T">The value type.</typeparam>
public sealed class ThemeToken<T>
{
    /// <summary>Initializes a new instance of the <see cref="ThemeToken{T}"/> class.</summary>
    /// <param name="name">The diagnostic name.</param>
    public ThemeToken(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
    }

    /// <summary>Gets the diagnostic name.</summary>
    public string Name { get; }
}

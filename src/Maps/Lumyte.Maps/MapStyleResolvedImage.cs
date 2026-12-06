namespace Lumyte.Maps;

/// <summary>An immutable image-name availability result; never owns or requests a graphics resource.</summary>
public sealed class MapStyleResolvedImage
{
    internal MapStyleResolvedImage(string name, bool available)
    {
        Name = name;
        Available = available;
    }

    /// <summary>Gets the requested prepared image name.</summary>
    public string Name { get; }

    /// <summary>Gets a value indicating whether the bound immutable catalog contains this name.</summary>
    public bool Available { get; }

    /// <inheritdoc/>
    public override string ToString() => Name;
}

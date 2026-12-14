using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Identifies an immutable texture declaration, not an allocation or execution handle.</summary>
public sealed class GraphicsTemplateTexture
{
    internal GraphicsTemplateTexture(object owner, int index, TextureDesc description, string name, bool input)
    {
        Owner = owner;
        Index = index;
        Description = description with { };
        Name = name;
        IsInput = input;
    }

    /// <summary>Gets the static allocation contract.</summary>
    public TextureDesc Description { get; }

    /// <summary>Gets the declaration name.</summary>
    public string Name { get; }

    /// <summary>Gets a value indicating whether Invoke must explicitly bind this symbol.</summary>
    public bool IsInput { get; }

    internal object Owner { get; }

    internal int Index { get; }
}

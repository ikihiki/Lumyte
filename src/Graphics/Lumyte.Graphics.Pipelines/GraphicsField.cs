namespace Lumyte.Graphics.Pipelines;

/// <summary>Identifies a field by definition-local identity, never by a string lookup.</summary>
public abstract class GraphicsField
{
    private protected GraphicsField(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Length > 256)
        {
            throw new ArgumentException("Field name budget exceeded.", nameof(name));
        }

        Name = name;
    }

    /// <summary>Gets the immutable diagnostic name.</summary>
    public string Name { get; }

    internal abstract Type PayloadType { get; }

    internal abstract object? Read(object? frame);
}

namespace Lumyte.Graphics.Pipelines;

/// <summary>Identifies a schema resource and its immutable descriptor.</summary>
public abstract class GraphicsResourceField : GraphicsField
{
    private protected GraphicsResourceField(string name, GraphicsResourceDescriptor descriptor)
        : base(name)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        Descriptor = descriptor;
    }

    /// <summary>Gets the immutable resource descriptor.</summary>
    public GraphicsResourceDescriptor Descriptor { get; }

    internal virtual bool IsNative => false;
}

namespace Lumyte.Graphics.Pipelines;

/// <summary>Projects a logical resource field from a typed stage payload.</summary>
/// <typeparam name="T">The payload type.</typeparam>
/// <typeparam name="TResource">The native resource interface.</typeparam>
public sealed class GraphicsResourceField<T, TResource> : GraphicsResourceField
    where TResource : class
{
    private readonly Func<T, GraphicsResourceValue<TResource>> _read;

    /// <summary>Initializes a new instance of the <see cref="GraphicsResourceField{T, TResource}"/> class.</summary>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="descriptor">The exact resource contract.</param>
    /// <param name="read">The logical field projection.</param>
    public GraphicsResourceField(string name, GraphicsResourceDescriptor<TResource> descriptor, Func<T, GraphicsResourceValue<TResource>> read)
        : base(name, descriptor)
    {
        ArgumentNullException.ThrowIfNull(read);
        _read = read;
    }

    internal override Type PayloadType => typeof(T);

    internal override object? Read(object? frame) => _read((T)frame!).Resource;
}

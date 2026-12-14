namespace Lumyte.Graphics.Pipelines;

/// <summary>Identifies one typed producer and its immutable logical resource schema.</summary>
/// <typeparam name="T">The payload type.</typeparam>
public readonly struct GraphicsValue<T>
{
    private readonly GraphicsShape<T>? _shape;

    internal GraphicsValue(object owner, int index, GraphicsShape<T> shape, IReadOnlyDictionary<GraphicsResourceField, GraphicsLogicalResource> resources, GraphicsTemplatePass? producer, bool recording)
    {
        Owner = owner;
        Index = index;
        _shape = shape;
        Resources = resources;
        Producer = producer;
        Recording = recording;
    }

    /// <summary>Gets the immutable field schema, rejecting an uninitialized value.</summary>
    public GraphicsShape<T> Shape => _shape ?? throw new InvalidOperationException("Default graphics value.");

    internal object? Owner { get; }

    internal int Index { get; }

    internal IReadOnlyDictionary<GraphicsResourceField, GraphicsLogicalResource> Resources { get; }

    internal GraphicsTemplatePass? Producer { get; }

    internal bool Recording { get; }

    /// <summary>Projects resource provenance without evaluating a payload or resolving native storage.</summary>
    /// <typeparam name="TResource">The native resource interface.</typeparam>
    /// <param name="field">The exact field in this value's schema.</param>
    /// <returns>The definition-local resource identity.</returns>
    public GraphicsResourceValue<TResource> Resource<TResource>(GraphicsResourceField<T, TResource> field)
        where TResource : class
    {
        ArgumentNullException.ThrowIfNull(field);
        _ = Shape;
        return Resources.TryGetValue(field, out GraphicsLogicalResource? resource) ? new(resource) : throw new ArgumentException("Foreign resource field.", nameof(field));
    }
}

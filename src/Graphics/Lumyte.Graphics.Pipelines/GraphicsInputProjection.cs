namespace Lumyte.Graphics.Pipelines;

/// <summary>Provides only previously acquired invocation-local field values.</summary>
/// <typeparam name="TFrame">The invocation frame type.</typeparam>
public sealed class GraphicsInputProjection<TFrame>
{
    private readonly IReadOnlyDictionary<GraphicsResourceField, GraphicsLogicalResource>? _resources;
    private readonly Dictionary<GraphicsField, object?> _values = new(ReferenceEqualityComparer.Instance);

    internal GraphicsInputProjection(GraphicsShape<TFrame> shape, TFrame frame, Action<TFrame>? validateInput = null, IReadOnlyDictionary<GraphicsResourceField, GraphicsLogicalResource>? resources = null)
    {
        ArgumentNullException.ThrowIfNull(shape);
        _resources = resources;
        validateInput?.Invoke(frame);
        foreach (GraphicsField field in shape.Fields)
        {
            _values.Add(field, field.Read(frame));
        }
    }

    /// <summary>Returns a checked logical input without exposing the acquired native resource.</summary>
    /// <typeparam name="TResource">The native resource interface.</typeparam>
    /// <param name="field">The exact native field from the input schema.</param>
    /// <returns>The immutable logical resource identity.</returns>
    public GraphicsResourceValue<TResource> Resource<TResource>(GraphicsNativeResourceField<TFrame, TResource> field)
        where TResource : class
    {
        ArgumentNullException.ThrowIfNull(field);
        if (!_values.ContainsKey(field) || _resources is null || !_resources.TryGetValue(field, out GraphicsLogicalResource? resource))
        {
            throw new ArgumentException("Foreign native input field.", nameof(field));
        }

        return new(resource);
    }

    /// <summary>Returns a cached value without invoking acquisition or snapshot callbacks again.</summary>
    /// <typeparam name="TValue">The declared CPU field type.</typeparam>
    /// <param name="field">The exact field declared by the root schema.</param>
    /// <returns>The invocation-local acquired value.</returns>
    public TValue Value<TValue>(GraphicsInputField<TFrame, TValue> field)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (!_values.TryGetValue(field, out object? value))
        {
            throw new ArgumentException("Field does not belong to this input projection.", nameof(field));
        }

        return (TValue)value!;
    }

    internal GraphicsResourceValue<Lumyte.Graphics.Abstractions.IGraphicsTexture> Resource(GraphicsLinkedTextureField<TFrame> field)
    {
        if (!_values.ContainsKey(field) || _resources is null || !_resources.TryGetValue(field, out GraphicsLogicalResource? resource))
        {
            throw new ArgumentException("Foreign linked input field.", nameof(field));
        }

        return new(resource);
    }

    internal GraphicsResourceValue<Lumyte.Graphics.Abstractions.IGraphicsTexture> Resource(GraphicsNativeOrLinkedTextureField<TFrame> field)
    {
        if (!_values.ContainsKey(field) || _resources is null || !_resources.TryGetValue(field, out GraphicsLogicalResource? resource))
        {
            throw new ArgumentException("Foreign acquired input field.", nameof(field));
        }

        return new(resource);
    }

    internal GraphicsNativeInput Native(GraphicsResourceField field) => (GraphicsNativeInput)_values[field]!;
}

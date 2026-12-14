namespace Lumyte.Graphics.Pipelines;

/// <summary>Immutable ordered field schema for a typed graphics value.</summary>
/// <typeparam name="T">The payload type.</typeparam>
public sealed class GraphicsShape<T>
{
    /// <summary>Initializes a new instance of the <see cref="GraphicsShape{T}"/> class by copying and validating fields.</summary>
    /// <param name="fields">The definition-local field declarations; empty for resource-free CPU values.</param>
    public GraphicsShape(IReadOnlyList<GraphicsField> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        if (fields.Count > 69632)
        {
            throw new ArgumentException("Shape field budget exceeded.", nameof(fields));
        }

        GraphicsField[] snapshot = fields.ToArray();
        if (snapshot.Count(field => field is not GraphicsResourceField) > 4096 || snapshot.OfType<GraphicsResourceField>().Count() > 65536)
        {
            throw new ArgumentException("Shape CPU or resource field budget exceeded.", nameof(fields));
        }

        var identities = new HashSet<GraphicsField>(ReferenceEqualityComparer.Instance);
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (GraphicsField field in snapshot)
        {
            if (field is null || field.PayloadType != typeof(T) || !identities.Add(field) || !names.Add(field.Name))
            {
                throw new ArgumentException("Shape contains a null, duplicate or incompatible field.", nameof(fields));
            }
        }

        Fields = Array.AsReadOnly(snapshot);
    }

    /// <summary>Gets the copied, read-only schema in declaration order.</summary>
    public IReadOnlyList<GraphicsField> Fields { get; }
}

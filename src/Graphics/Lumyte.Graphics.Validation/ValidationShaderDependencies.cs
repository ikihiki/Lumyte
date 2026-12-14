using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Validation;

// Immutable per-element snapshots let a smaller logical range ignore stale or unwritten tail references.
internal sealed class ValidationShaderDependencies : IShaderReferenceMetadata
{
    private readonly IShaderReferenceMetadata?[] _elements;
    private readonly ulong _stride;

    internal ValidationShaderDependencies(ulong count, ulong stride, bool knownEmpty)
    {
        _elements = new IShaderReferenceMetadata?[checked((int)count)];
        _stride = stride;
        if (knownEmpty)
        {
            Array.Fill(_elements, new ShaderDependencyMetadata([]));
        }
    }

    private ValidationShaderDependencies(IShaderReferenceMetadata?[] elements, ulong stride)
    {
        _elements = elements;
        _stride = stride;
    }

    public IReadOnlyList<IShaderReference> References => Slice(0, checked((ulong)_elements.Length * _stride)).References;

    internal IShaderReferenceMetadata Slice(ulong offset, ulong size)
    {
        if (offset % _stride != 0 || size % _stride != 0 || offset / _stride > (ulong)_elements.Length || size / _stride > (ulong)_elements.Length - (offset / _stride))
        {
            throw new ArgumentOutOfRangeException(nameof(size));
        }

        var references = new List<IShaderReference>();
        for (ulong i = offset / _stride; i < (offset + size) / _stride; i++)
        {
            IShaderReferenceMetadata item = _elements[checked((int)i)] ?? throw new InvalidOperationException("Validation: shader dependencies are unknown in the requested range; rewrite that range.");
            references.AddRange(item.References);
        }

        return new ShaderDependencyMetadata(references.Distinct<IShaderReference>(ReferenceEqualityComparer.Instance));
    }

    internal ValidationShaderDependencies Replace(ulong offset, IReadOnlyList<IShaderReferenceMetadata> values)
    {
        if (offset > (ulong)_elements.Length || (ulong)values.Count > (ulong)_elements.Length - offset)
        {
            throw new ArgumentOutOfRangeException(nameof(offset));
        }

        var next = (IShaderReferenceMetadata?[])_elements.Clone();
        for (int i = 0; i < values.Count; i++)
        {
            next[checked((int)offset + i)] = values[i];
        }

        return new(next, _stride);
    }

    internal ValidationShaderDependencies Copy(ValidationShaderDependencies source, ulong sourceOffset, ulong destinationOffset, ulong count)
    {
        var values = new IShaderReferenceMetadata[checked((int)count)];
        for (ulong i = 0; i < count; i++)
        {
            values[checked((int)i)] = source.Slice(checked((sourceOffset + i) * source._stride), source._stride);
        }

        return Replace(destinationOffset, values);
    }
}

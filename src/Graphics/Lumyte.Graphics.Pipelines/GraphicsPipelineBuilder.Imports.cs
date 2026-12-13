namespace Lumyte.Graphics.Pipelines;

/// <summary>Indexes imported native allocations without changing first-import semantics.</summary>
public partial class GraphicsPipelineBuilder
{
    // Registration order defines the first native import. The index follows the
    // resource list, including native samplers that do not use Register.
    private readonly Dictionary<object, GraphicsPipelineResource> _resourcesByAllocation = new(ReferenceEqualityComparer.Instance);

    private TResource? FindImported<TResource>(object? allocation)
        where TResource : GraphicsPipelineResource
    {
        if (allocation is not null)
        {
            if (!_resourcesByAllocation.TryGetValue(allocation, out GraphicsPipelineResource? first))
            {
                return null;
            }

            if (first is TResource typed)
            {
                return typed;
            }
        }

        // Preserve the original typed-first semantics for mixed-kind backend
        // objects and null allocations; normal imported resources use the index.
        return _resources.OfType<TResource>().FirstOrDefault(resource => ReferenceEquals(resource.Allocation, allocation));
    }

    private GraphicsPipelineResource? FindImported(object? allocation)
        => allocation is not null ? _resourcesByAllocation.GetValueOrDefault(allocation) : _resources.FirstOrDefault(resource => resource.Allocation is null);

    private void IndexResource(GraphicsPipelineResource resource)
    {
        if (resource.Allocation is { } allocation)
        {
            _resourcesByAllocation.TryAdd(allocation, resource);
        }
    }
}

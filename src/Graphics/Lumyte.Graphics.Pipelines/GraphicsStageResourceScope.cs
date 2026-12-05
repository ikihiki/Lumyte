using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

internal sealed class GraphicsStageResourceScope
{
    private readonly IReadOnlyDictionary<GraphicsResourceField, GraphicsLogicalResource> _all;
    private readonly GraphicsResourceAccess[] _accesses;
    private readonly GraphicsReferenceRequirement[] _references;

    internal GraphicsStageResourceScope(IReadOnlyDictionary<GraphicsResourceField, GraphicsLogicalResource> input, IReadOnlyDictionary<GraphicsResourceField, GraphicsLogicalResource> output, GraphicsResourceAccess[] accesses, GraphicsReferenceRequirement[] references)
    {
        var all = new Dictionary<GraphicsResourceField, GraphicsLogicalResource>(input);
        foreach ((GraphicsResourceField field, GraphicsLogicalResource resource) in output)
        {
            all[field] = resource;
        }

        _all = all;
        _accesses = accesses;
        _references = references;
    }

    internal GraphicsLogicalResource Check<TResource>(GraphicsResourceValue<TResource> value, bool access = false)
        where TResource : class
    {
        GraphicsLogicalResource resource = value.Resource ?? throw new ArgumentException("Default logical resource.", nameof(value));
        if (!_all.Values.Contains(resource) || (access && !_accesses.Any(declaration => ReferenceEquals(_all[declaration.Field], resource))))
        {
            throw new ArgumentException("Resource is not declared for this stage.", nameof(value));
        }

        return resource;
    }

    internal GraphicsLogicalResource Reference<TResource>(GraphicsResourceValue<TResource> value, GraphicsResourceRange range)
        where TResource : class
    {
        GraphicsLogicalResource resource = Check(value);
        if (!_references.OfType<GraphicsReferenceRequirement.ResourceReference>().Any(reference => ReferenceEquals(_all[reference.Field], resource) && reference.Range == range))
        {
            throw new ArgumentException("Opaque reference is not declared at this exact range.", nameof(value));
        }

        return resource;
    }

    internal GraphicsLogicalResource View(GraphicsResourceValue<IGraphicsTexture> value, TextureViewDesc? description)
    {
        GraphicsLogicalResource resource = Check(value, true);
        var texture = (TextureDesc)resource.Descriptor.Recipe;
        TextureViewDesc requested = GraphicsViewRecipe.Normalize(texture, description);
        if (!_accesses.Any(access => ReferenceEquals(_all[access.Field], resource) && access.Range.View is { } declared && GraphicsViewRecipe.Normalize(texture, declared) == requested))
        {
            throw new ArgumentException("Texture view recipe is not declared by this stage contract.", nameof(description));
        }

        return resource;
    }

    internal void Sampler(SamplerDesc description)
    {
        if (!_references.OfType<GraphicsReferenceRequirement.SamplerReference>().Any(reference => reference.Description == description))
        {
            throw new ArgumentException("Sampler reference is not declared.", nameof(description));
        }
    }

    internal GraphicsLogicalResource Upload<TResource>(GraphicsResourceValue<TResource> value, ulong offset, ulong count)
        where TResource : class
    {
        ArgumentOutOfRangeException.ThrowIfZero(count);
        ulong end = checked(offset + count);
        GraphicsLogicalResource resource = Check(value);
        if (!_accesses.Any(access => ReferenceEquals(_all[access.Field], resource) && (access.Scope.Access & ResourceAccess.HostWrite) != 0 && access.Range.View is null && offset >= access.Range.Offset && (access.Range.Count is null || end <= checked(access.Range.Offset + access.Range.Count.Value))))
        {
            throw new ArgumentException("Upload write is outside the declared HostWrite range.", nameof(value));
        }

        return resource;
    }
}

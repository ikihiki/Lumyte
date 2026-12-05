namespace Lumyte.Graphics.Pipelines;

/// <summary>Identifies a logical resource without exposing native storage or GPU contents.</summary>
/// <typeparam name="TResource">The resource interface.</typeparam>
public readonly struct GraphicsResourceValue<TResource>
    where TResource : class
{
    internal GraphicsResourceValue(GraphicsLogicalResource resource)
    {
        Resource = resource;
    }

    internal GraphicsLogicalResource? Resource { get; }
}

namespace Lumyte.Pipelines;

/// <summary>An opaque builder-owned stage identity; default and foreign handles are rejected.</summary>
public readonly struct PipelineStageHandle
{
    internal PipelineStageHandle(PipelineGraphBuilder owner, int index)
    {
        Owner = owner;
        Index = index;
    }

    internal PipelineGraphBuilder? Owner { get; }

    internal int Index { get; }
}

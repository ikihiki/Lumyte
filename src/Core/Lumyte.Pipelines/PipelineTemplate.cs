namespace Lumyte.Pipelines;

/// <summary>Reusable immutable logical metadata, with no executable state or stage instances.</summary>
public sealed class PipelineTemplate
{
    internal PipelineTemplate(StageDefinition[] stages, EdgeDefinition[] edges)
    {
        Stages = stages;
        Edges = edges;
    }

    /// <summary>Gets the flattened stage count.</summary>
    public int StageCount => Stages.Length;

    internal StageDefinition[] Stages { get; }

    internal EdgeDefinition[] Edges { get; }
}

namespace Lumyte.Pipelines;

/// <summary>Combines predecessor conditions after all predecessors terminate.</summary>
public enum PipelineJoin
{
    /// <summary>Every incoming condition must match.</summary>
    All,

    /// <summary>At least one incoming condition must match.</summary>
    Any,
}

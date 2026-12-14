namespace Lumyte.Pipelines;

/// <summary>One execution's typed external invocation adapter.</summary>
internal interface IInvocation
{
    /// <summary>Starts external work.</summary>
    /// <param name="key">The logical identifier.</param>
    /// <param name="stage">The flattened call site.</param>
    /// <param name="completion">The end capability.</param>
    void Start(LogicalStageKey key, int stage, PipelineStageCompletionToken completion);
}

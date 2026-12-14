namespace Lumyte.Pipelines;

/// <summary>Borrowed external dispatcher holding targets and typed application state.</summary>
/// <typeparam name="TContext">The strongly typed execution input.</typeparam>
public interface IPipelineStageExecutor<TContext>
{
    /// <summary>Starts work and eventually ends the supplied token exactly once. May end inline.</summary>
    /// <remarks>
    /// Return promptly. Throws fault the plan even after inline completion; started siblings still drain.
    /// A throw without a terminal notification declares this stage ended; do not leave external work pending.
    /// </remarks>
    /// <param name="key">What to execute.</param>
    /// <param name="callSiteId">The flattened stage index, unique within this execution.</param>
    /// <param name="context">The execution input, not retained in compiled metadata.</param>
    /// <param name="completion">The nonforgeable end notification capability.</param>
    void Start(LogicalStageKey key, int callSiteId, TContext context, PipelineStageCompletionToken completion);
}

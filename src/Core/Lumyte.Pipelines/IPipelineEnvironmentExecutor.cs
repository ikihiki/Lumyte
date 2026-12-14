namespace Lumyte.Pipelines;

/// <summary>Executes typed stages and enters and exits explicit compiled boundaries.</summary>
/// <typeparam name="TEnvironment">The borrowed execution environment type.</typeparam>
public interface IPipelineEnvironmentExecutor<TEnvironment> : IPipelineStageExecutor<TEnvironment>
{
    /// <summary>Enters a boundary instead of starting its representative stage directly.</summary>
    /// <remarks>End the token only after the boundary's actual work is observed and drained.</remarks>
    /// <param name="key">The representative logical work identifier.</param>
    /// <param name="callSiteId">The compiled dispatch index.</param>
    /// <param name="environment">The incoming environment; never overwrite a shared parent.</param>
    /// <param name="completion">The outer boundary completion capability.</param>
    void EnterBoundary(LogicalStageKey key, int callSiteId, TEnvironment environment, PipelineStageCompletionToken completion);

    /// <summary>Runs once after an entered boundary reports termination, before downstream release.</summary>
    /// <remarks>Run synchronously and do not block. Runs on the notifying thread; no thread marshalling is implied. Unentered skipped boundaries do not exit. A thrown hook error faults a successful or canceled boundary; an existing boundary fault keeps priority.</remarks>
    /// <param name="key">The boundary work identifier.</param>
    /// <param name="callSiteId">The compiled dispatch index.</param>
    /// <param name="environment">The same incoming environment passed to entry.</param>
    /// <param name="outcome">The actual boundary result, not the whole plan's cancellation state.</param>
    void ExitBoundary(LogicalStageKey key, int callSiteId, TEnvironment environment, PipelineBoundaryOutcome outcome)
    {
    }
}

namespace Lumyte.Pipelines;

/// <summary>Executes typed stages and enters explicit compiled boundaries.</summary>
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
}

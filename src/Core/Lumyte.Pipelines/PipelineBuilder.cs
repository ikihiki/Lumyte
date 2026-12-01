namespace Lumyte.Pipelines;

/// <summary>Composes metadata and compiles exactly one executable plan. Not thread safe.</summary>
/// <param name="budget">Finite capacity limits, or defaults.</param>
public sealed class PipelineBuilder(PipelineBudget? budget = null) : PipelineGraphBuilder(budget)
{
    /// <summary>Freezes this builder and creates a fresh one-shot plan; rejects cycles.</summary>
    /// <returns>The prestart executable graph.</returns>
    public CompiledPipelinePlan Compile()
    {
        PipelineTemplate metadata = Freeze();
        return new CompiledPipelinePlan(metadata, Budget.MaxControls);
    }
}

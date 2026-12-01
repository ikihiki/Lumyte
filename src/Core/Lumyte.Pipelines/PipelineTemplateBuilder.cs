namespace Lumyte.Pipelines;

/// <summary>Builds only reusable immutable metadata, never an executable plan. Not thread safe.</summary>
/// <param name="budget">Finite capacity limits, or defaults.</param>
public sealed class PipelineTemplateBuilder(PipelineBudget? budget = null) : PipelineGraphBuilder(budget)
{
    /// <summary>Freezes this builder and creates validated immutable metadata.</summary>
    /// <returns>The reusable template.</returns>
    public PipelineTemplate Build() => Freeze();
}

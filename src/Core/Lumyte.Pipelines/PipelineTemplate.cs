namespace Lumyte.Pipelines;

/// <summary>Reusable immutable logical metadata, with no executable state or stage instances.</summary>
public sealed class PipelineTemplate
{
    /// <summary>Initializes a new instance of the <see cref="PipelineTemplate"/> class, validating and snapshotting caller data.</summary>
    /// <remarks>Keep input spans unchanged until this constructor exits. Subsequent caller-array changes are isolated.</remarks>
    /// <param name="stages">Call sites; array position is the stage identity.</param>
    /// <param name="dependencies">Directed Before-to-After conditions, copied into CSR order.</param>
    /// <param name="budget">Finite capacities, or defaults.</param>
    public PipelineTemplate(ReadOnlySpan<PipelineStageDefinition> stages, ReadOnlySpan<PipelineDependency> dependencies, PipelineBudget? budget = null)
    {
        Definition = PipelineDefinition.Create(stages, dependencies, budget);
    }

    /// <summary>Gets the flattened stage count.</summary>
    public int StageCount => Definition.Stages.Length;

    /// <summary>Gets a read-only view of snapshotted call-site descriptors.</summary>
    public ReadOnlySpan<PipelineStageDefinition> Stages => Definition.Stages;

    /// <summary>Gets a read-only view of snapshotted dependencies in CSR source order.</summary>
    public ReadOnlySpan<PipelineDependency> Dependencies => Definition.Dependencies;

    internal PipelineDefinition Definition { get; }

    /// <summary>Creates new immutable metadata by concatenating two templates and adding cross-boundary conditions.</summary>
    /// <remarks>
    /// The second template's indices are rebased; cross-dependency indices already address the combined graph.
    /// Keep the cross-dependency span unchanged until this call exits; later caller-array changes are isolated.
    /// </remarks>
    /// <param name="next">The second template; may be this same instance.</param>
    /// <param name="crossDependencies">Additional Before-to-After conditions using combined graph indices.</param>
    /// <param name="budget">Capacities checked before combined storage allocation, or defaults.</param>
    /// <returns>Fresh flattened metadata; neither input changes.</returns>
    public PipelineTemplate Concat(PipelineTemplate next, ReadOnlySpan<PipelineDependency> crossDependencies = default, PipelineBudget? budget = null)
    {
        ArgumentNullException.ThrowIfNull(next);
        int stageCount = checked(StageCount + next.StageCount);
        int edgeCount = checked(Dependencies.Length + next.Dependencies.Length + crossDependencies.Length);
        PipelineBudget limits = PipelineDefinition.CheckCounts(stageCount, edgeCount, budget);
        int controls = checked(Definition.ControlCount + next.Definition.ControlCount);
        if (controls > limits.MaxControls)
        {
            throw new InvalidOperationException("Control capacity exceeded.");
        }

        int[] incoming = new int[stageCount];
        Definition.Incoming.CopyTo(incoming, 0);
        next.Definition.Incoming.CopyTo(incoming, StageCount);
        foreach (PipelineDependency edge in crossDependencies)
        {
            PipelineDefinition.ValidateEdge(edge, stageCount);
            if (incoming[edge.After]++ == 1)
            {
                controls++;
            }
        }

        if (controls > limits.MaxControls)
        {
            throw new InvalidOperationException("Control capacity exceeded.");
        }

        var stages = new PipelineStageDefinition[stageCount];
        Stages.CopyTo(stages);
        next.Stages.CopyTo(stages.AsSpan(StageCount));
        var dependencies = new PipelineDependency[edgeCount];
        Dependencies.CopyTo(dependencies);
        int cursor = Dependencies.Length;
        foreach (PipelineDependency edge in next.Dependencies)
        {
            dependencies[cursor++] = new PipelineDependency(checked(StageCount + edge.Before), checked(StageCount + edge.After), edge.Condition);
        }

        crossDependencies.CopyTo(dependencies.AsSpan(cursor));
        return new PipelineTemplate(stages, dependencies, limits);
    }
}

namespace Lumyte.Pipelines;

internal sealed class PipelineDefinition(PipelineStageDefinition[] stages, PipelineDependency[] dependencies, int[] incoming, int controlCount)
{
    internal PipelineStageDefinition[] Stages { get; } = stages;

    internal PipelineDependency[] Dependencies { get; } = dependencies;

    internal int[] Incoming { get; } = incoming;

    internal int ControlCount { get; } = controlCount;

    internal static PipelineBudget CheckCounts(int stageCount, int edgeCount, PipelineBudget? budget)
    {
        PipelineBudget limits = budget ?? new PipelineBudget();
        ArgumentOutOfRangeException.ThrowIfNegative(limits.MaxStages);
        ArgumentOutOfRangeException.ThrowIfNegative(limits.MaxEdges);
        ArgumentOutOfRangeException.ThrowIfNegative(limits.MaxControls);
        if (stageCount > limits.MaxStages || edgeCount > limits.MaxEdges)
        {
            throw new InvalidOperationException("Pipeline capacity exceeded.");
        }

        return limits;
    }

    internal static PipelineDefinition FromTemplate(PipelineTemplate template, PipelineBudget? budget)
    {
        ArgumentNullException.ThrowIfNull(template);
        PipelineBudget limits = CheckCounts(template.StageCount, template.Dependencies.Length, budget);
        if (template.Definition.ControlCount > limits.MaxControls)
        {
            throw new InvalidOperationException("Control capacity exceeded.");
        }

        return template.Definition;
    }

    internal static PipelineDefinition Create(ReadOnlySpan<PipelineStageDefinition> stages, ReadOnlySpan<PipelineDependency> dependencies, PipelineBudget? budget)
    {
        PipelineBudget limits = CheckCounts(stages.Length, dependencies.Length, budget);
        foreach (PipelineStageDefinition stage in stages)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(stage.Key.Id);
            if (!Enum.IsDefined(stage.Join))
            {
                throw new ArgumentOutOfRangeException(nameof(stages));
            }
        }

        foreach (PipelineDependency edge in dependencies)
        {
            ValidateEdge(edge, stages.Length);
        }

        int[] incoming = new int[stages.Length];
        int controls = 0;
        var unique = new HashSet<PipelineDependency>();
        foreach (PipelineDependency edge in dependencies)
        {
            if (!unique.Add(edge))
            {
                throw new ArgumentException("Duplicate dependency triple.", nameof(dependencies));
            }

            if (++incoming[edge.After] == 2 && ++controls > limits.MaxControls)
            {
                throw new InvalidOperationException("Control capacity exceeded.");
            }
        }

        int[] begins = new int[checked(stages.Length + 1)];
        foreach (PipelineDependency edge in dependencies)
        {
            begins[edge.Before + 1]++;
        }

        for (int i = 1; i < begins.Length; i++)
        {
            begins[i] += begins[i - 1];
        }

        int[] cursor = (int[])begins.Clone();
        var sorted = new PipelineDependency[dependencies.Length];
        foreach (PipelineDependency edge in dependencies)
        {
            sorted[cursor[edge.Before]++] = edge;
        }

        int[] remaining = (int[])incoming.Clone();
        var ready = new Queue<int>(stages.Length);
        for (int i = 0; i < remaining.Length; i++)
        {
            if (remaining[i] == 0)
            {
                ready.Enqueue(i);
            }
        }

        int visited = 0;
        while (ready.TryDequeue(out int stage))
        {
            visited++;
            for (int i = begins[stage]; i < begins[stage + 1]; i++)
            {
                if (--remaining[sorted[i].After] == 0)
                {
                    ready.Enqueue(sorted[i].After);
                }
            }
        }

        if (visited != stages.Length)
        {
            throw new InvalidOperationException("Dependency cycle.");
        }

        return new PipelineDefinition(stages.ToArray(), sorted, incoming, controls);
    }

    internal static void ValidateEdge(PipelineDependency edge, int stageCount)
    {
        if ((uint)edge.Before >= (uint)stageCount || (uint)edge.After >= (uint)stageCount)
        {
            throw new ArgumentOutOfRangeException(nameof(edge));
        }

        if (edge.Before == edge.After)
        {
            throw new ArgumentException("Self-dependency.", nameof(edge));
        }

        if (!Enum.IsDefined(edge.Condition))
        {
            throw new ArgumentOutOfRangeException(nameof(edge));
        }
    }
}

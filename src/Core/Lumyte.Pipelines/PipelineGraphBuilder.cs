namespace Lumyte.Pipelines;

/// <summary>Common metadata composition operations. Dispose and freeze prohibit further mutation.</summary>
public abstract class PipelineGraphBuilder : IDisposable
{
    private readonly List<StageDefinition> _stages = [];
    private readonly List<EdgeDefinition> _edges = [];
    private readonly HashSet<EdgeDefinition> _uniqueEdges = [];
    private bool _closed;

    private protected PipelineGraphBuilder(PipelineBudget? budget)
    {
        Budget = budget ?? new PipelineBudget();
        ArgumentOutOfRangeException.ThrowIfNegative(Budget.MaxStages);
        ArgumentOutOfRangeException.ThrowIfNegative(Budget.MaxEdges);
        ArgumentOutOfRangeException.ThrowIfNegative(Budget.MaxControls);
    }

    private protected PipelineBudget Budget { get; }

    /// <summary>Adds a logical call site. Cleanup stages remain eligible after fault or cancellation.</summary>
    /// <param name="key">The logical work identifier; default is invalid.</param>
    /// <param name="join">How incoming conditions combine.</param>
    /// <param name="cleanup">Whether this stage may start during failure or cancellation.</param>
    /// <returns>A builder-owned handle.</returns>
    public PipelineStageHandle Add(LogicalStageKey key, PipelineJoin join = PipelineJoin.All, bool cleanup = false)
    {
        VerifyOpen();
        ArgumentException.ThrowIfNullOrWhiteSpace(key.Id);
        if (!Enum.IsDefined(join))
        {
            throw new ArgumentOutOfRangeException(nameof(join));
        }

        Reserve(1, 0);
        _stages.Add(new StageDefinition(key, join, cleanup));
        return new PipelineStageHandle(this, _stages.Count - 1);
    }

    /// <summary>Adds a dependency. Always edges also propagate skipped predecessors.</summary>
    /// <remarks>
    /// Identity includes both endpoints and the condition; exact duplicates are rejected.
    /// Different conditions on the same endpoints are separate inputs combined by the successor join.
    /// </remarks>
    /// <param name="after">The successor.</param>
    /// <param name="before">The predecessor.</param>
    /// <param name="condition">The terminal condition to test.</param>
    public void After(PipelineStageHandle after, PipelineStageHandle before, PipelineCondition condition = PipelineCondition.Success)
    {
        VerifyOpen();
        VerifyHandle(after);
        VerifyHandle(before);
        if (!Enum.IsDefined(condition))
        {
            throw new ArgumentOutOfRangeException(nameof(condition));
        }

        var edge = new EdgeDefinition(before.Index, after.Index, condition);
        if (_uniqueEdges.Contains(edge))
        {
            throw new ArgumentException("Duplicate dependency.", nameof(before));
        }

        Reserve(0, 1);
        _edges.Add(edge);
        _uniqueEdges.Add(edge);
    }

    /// <summary>Flattens a fresh template invocation; returned handles have this builder's ownership.</summary>
    /// <param name="template">Immutable metadata to copy.</param>
    /// <returns>Handles indexed by the template's local call-site index.</returns>
    public PipelineStageHandle[] Include(PipelineTemplate template)
    {
        VerifyOpen();
        ArgumentNullException.ThrowIfNull(template);
        Reserve(template.Stages.Length, template.Edges.Length);
        int offset = _stages.Count;
        var handles = new PipelineStageHandle[template.Stages.Length];
        _stages.AddRange(template.Stages);
        for (int i = 0; i < handles.Length; i++)
        {
            handles[i] = new PipelineStageHandle(this, offset + i);
        }

        foreach (EdgeDefinition edge in template.Edges)
        {
            var copy = new EdgeDefinition(offset + edge.Before, offset + edge.After, edge.Condition);
            _edges.Add(copy);
            _uniqueEdges.Add(copy);
        }

        return handles;
    }

    /// <summary>Closes the builder. Executable plans and templates already produced remain valid.</summary>
    public void Dispose() => _closed = true;

    private protected PipelineTemplate Freeze()
    {
        VerifyOpen();
        _closed = true;
        int[] incoming = new int[_stages.Count];
        int[] begins = new int[_stages.Count + 1];
        foreach (EdgeDefinition edge in _edges)
        {
            incoming[edge.After]++;
            begins[edge.Before + 1]++;
        }

        int controls = incoming.Count(count => count > 1);
        if (controls > Budget.MaxControls)
        {
            throw new InvalidOperationException("Control capacity exceeded.");
        }

        for (int i = 1; i < begins.Length; i++)
        {
            begins[i] += begins[i - 1];
        }

        int[] cursor = (int[])begins.Clone();
        var sorted = new EdgeDefinition[_edges.Count];
        foreach (EdgeDefinition edge in _edges)
        {
            sorted[cursor[edge.Before]++] = edge;
        }

        var ready = new Queue<int>();
        for (int i = 0; i < incoming.Length; i++)
        {
            if (incoming[i] == 0)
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
                if (--incoming[sorted[i].After] == 0)
                {
                    ready.Enqueue(sorted[i].After);
                }
            }
        }

        if (visited != _stages.Count)
        {
            throw new InvalidOperationException("Dependency cycle.");
        }

        return new PipelineTemplate(_stages.ToArray(), sorted);
    }

    private void VerifyOpen()
    {
        if (_closed)
        {
            throw new InvalidOperationException("Builder is frozen or disposed.");
        }
    }

    private void VerifyHandle(PipelineStageHandle handle)
    {
        if (handle.Owner != this || (uint)handle.Index >= (uint)_stages.Count)
        {
            throw new ArgumentException("Default or foreign stage handle.", nameof(handle));
        }
    }

    private void Reserve(int stages, int edges)
    {
        if (stages > Budget.MaxStages - _stages.Count || edges > Budget.MaxEdges - _edges.Count)
        {
            throw new InvalidOperationException("Pipeline capacity exceeded.");
        }
    }
}

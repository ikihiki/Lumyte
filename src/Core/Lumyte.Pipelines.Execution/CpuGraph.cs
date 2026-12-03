namespace Lumyte.Pipelines.Execution;

internal sealed class CpuGraph
{
    private readonly PipelineBudget _budget;
    private readonly List<CpuNodeFactory> _factories = [];
    private readonly List<PipelineStageDefinition> _stages = [];
    private readonly List<PipelineDependency> _edges = [];
    private readonly List<int[]> _gates = [];
    private readonly HashSet<string> _names = new(StringComparer.Ordinal);
    private int _controls;
    private bool _closed;

    internal CpuGraph(PipelineBudget? budget)
    {
        PipelineBudget limits = budget ?? new PipelineBudget();
        _budget = new PipelineBudget { MaxStages = limits.MaxStages, MaxEdges = limits.MaxEdges, MaxControls = limits.MaxControls };
        ArgumentOutOfRangeException.ThrowIfNegative(_budget.MaxStages);
        ArgumentOutOfRangeException.ThrowIfNegative(_budget.MaxEdges);
        ArgumentOutOfRangeException.ThrowIfNegative(_budget.MaxControls);
        if (_budget.MaxStages == 0)
        {
            throw new InvalidOperationException("Input requires stage capacity.");
        }
    }

    internal object Owner { get; } = new();

    internal void Input<T>() => Add("Input", [], default, new CpuNodeFactory((slots, map) => new CpuInputNode<T>(slots.Get<T>(map[0]))));

    internal int Unary<T, TRight>(string name, int input, Func<T, TRight> operation, CpuCondition condition)
    {
        ArgumentNullException.ThrowIfNull(operation);
        int output = _factories.Count;
        return Add(name, [input], condition, new CpuNodeFactory((slots, map) => new CpuUnaryNode<T, TRight>(slots.Get<T>(map[input]), slots.Get<TRight>(map[output]), operation)));
    }

    internal int Binary<TLeft, TRight, TOutput>(string name, int left, int right, Func<TLeft, TRight, TOutput> operation, CpuCondition condition)
    {
        ArgumentNullException.ThrowIfNull(operation);
        int output = _factories.Count;
        return Add(name, [left, right], condition, new CpuNodeFactory((slots, map) => new CpuBinaryNode<TLeft, TRight, TOutput>(slots.Get<TLeft>(map[left]), slots.Get<TRight>(map[right]), slots.Get<TOutput>(map[output]), operation)));
    }

    internal int AsyncUnary<T, TRight>(string name, int input, Func<T, CancellationToken, ValueTask<TRight>> operation, CpuCondition condition)
    {
        ArgumentNullException.ThrowIfNull(operation);
        int output = _factories.Count;
        return Add(name, [input], condition, new CpuNodeFactory((slots, map) => new CpuAsyncUnaryNode<T, TRight>(slots.Get<T>(map[input]), slots.Get<TRight>(map[output]), operation)));
    }

    internal int AsyncBinary<TLeft, TRight, TOutput>(string name, int left, int right, Func<TLeft, TRight, CancellationToken, ValueTask<TOutput>> operation, CpuCondition condition)
    {
        ArgumentNullException.ThrowIfNull(operation);
        int output = _factories.Count;
        return Add(name, [left, right], condition, new CpuNodeFactory((slots, map) => new CpuAsyncBinaryNode<TLeft, TRight, TOutput>(slots.Get<TLeft>(map[left]), slots.Get<TRight>(map[right]), slots.Get<TOutput>(map[output]), operation)));
    }

    internal CpuBranch Branch(string name, int input)
    {
        int index = Add(name, [input], default, new CpuNodeFactory((slots, map) => new CpuBranchNode(slots.Get<bool>(map[input]))));
        return new CpuBranch(Owner, index);
    }

    internal int Merge<T>(string name, int left, int right)
    {
        if (left == right)
        {
            throw new ArgumentException("Merge requires distinct candidates.", nameof(right));
        }

        int output = _factories.Count;
        return Add(name, [left, right], default, new CpuNodeFactory((slots, map) => new CpuMergeNode<T>(slots.Get<T>(map[left]), slots.Get<T>(map[right]), slots.Get<T>(map[output]))), PipelineJoin.Any);
    }

    internal int Verify(object? owner, int stage)
    {
        VerifyOpen();
        if (owner != Owner || (uint)stage >= (uint)_factories.Count)
        {
            throw new ArgumentException("Default or foreign value.");
        }

        return stage;
    }

    internal int Invoke<T, TRight>(string name, CpuPipelineTemplate<T, TRight> template, int input, CpuCondition condition)
    {
        VerifyOpen();
        ArgumentNullException.ThrowIfNull(template);
        CpuDefinition definition = template.Pin();
        VerifyCondition(condition);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        int offset = _factories.Count;
        int originalCount = definition.Factories.Length;
        int anyCount = 0;
        int guardDuplicates = 0;
        int controls = condition.Owner is null ? 0 : 1;
        for (int i = 1; i < originalCount; i++)
        {
            int incomingCount = 0;
            bool existingGuard = false;
            foreach (PipelineDependency edge in definition.Metadata.Dependencies)
            {
                if (edge.After == i)
                {
                    incomingCount = checked(incomingCount + 1);
                    existingGuard |= edge.Before == 0 && edge.Condition == PipelineCondition.Success;
                }
            }

            if (definition.Metadata.Stages[i].Join == PipelineJoin.Any)
            {
                anyCount = checked(anyCount + 1);
                controls = checked(controls + 1 + (incomingCount > 1 ? 1 : 0));
            }
            else
            {
                guardDuplicates += existingGuard ? 1 : 0;
                controls = checked(controls + (incomingCount + (existingGuard ? 0 : 1) > 1 ? 1 : 0));
            }
        }

        int count = checked(originalCount + anyCount);
        int edgeCount = checked(definition.Metadata.Dependencies.Length + originalCount - 1 - guardDuplicates + anyCount + 1 + (condition.Owner is null ? 0 : 1));
        if (checked(offset + count) > _budget.MaxStages || checked(_edges.Count + edgeCount) > _budget.MaxEdges || checked(_controls + controls) > _budget.MaxControls)
        {
            throw new InvalidOperationException("Expanded invocation capacity exceeded.");
        }

        int[] remap = Enumerable.Range(offset, originalCount).ToArray();
        int[] incoming = (int[])remap.Clone();
        int next = checked(offset + originalCount);
        for (int i = 1; i < originalCount; i++)
        {
            if (definition.Metadata.Stages[i].Join == PipelineJoin.Any)
            {
                incoming[i] = next++;
            }
        }

        var added = new HashSet<PipelineDependency> { new(input, offset) };
        if (condition.Owner is not null)
        {
            added.Add(new PipelineDependency(condition.Stage, offset, condition.Selected ? PipelineCondition.True : PipelineCondition.False));
        }

        foreach (PipelineDependency edge in definition.Metadata.Dependencies)
        {
            added.Add(new PipelineDependency(remap[edge.Before], incoming[edge.After], edge.Condition));
        }

        for (int i = 1; i < originalCount; i++)
        {
            added.Add(new PipelineDependency(offset, remap[i]));
            if (incoming[i] != remap[i])
            {
                added.Add(new PipelineDependency(incoming[i], remap[i]));
            }
        }

        if (added.Count != edgeCount)
        {
            throw new InvalidOperationException("Expanded dependency preflight disagrees with lowering.");
        }

        string[] names = new string[count];
        var factories = new CpuNodeFactory[count];
        int[][] gates = new int[count][];
        for (int i = 0; i < count; i++)
        {
            names[i] = i == 0 ? name : name + "/" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (_names.Contains(names[i]))
            {
                throw new ArgumentException("Duplicate invocation stage name.", nameof(name));
            }
        }

        factories[0] = new CpuNodeFactory((slots, map) => new CpuRelayNode<T>(slots.Get<T>(map[input]), slots.Get<T>(map[offset])));
        gates[0] = [];
        for (int i = 1; i < originalCount; i++)
        {
            CpuNodeFactory factory = definition.Factories[i];
            factories[i] = new CpuNodeFactory((slots, map) => factory.Create(slots, remap.Select(index => map[index]).ToArray()));
            gates[i] = definition.Gates[i].Select(index => remap[index]).Append(offset).Distinct().ToArray();
        }

        // Any readiness is separate from invocation activation. The actual operation
        // uses an All join, so a skipped relay genuinely skips it in Core.
        for (int i = originalCount; i < count; i++)
        {
            factories[i] = new CpuNodeFactory(static (_, _) => new CpuControlNode());
            gates[i] = [];
        }

        int oldEdges = _edges.Count;
        try
        {
            for (int i = 0; i < count; i++)
            {
                _names.Add(names[i]);
                _factories.Add(factories[i]);
                _stages.Add(new PipelineStageDefinition(new LogicalStageKey(names[i]), i >= originalCount ? PipelineJoin.Any : PipelineJoin.All));
                _gates.Add(gates[i]);
            }

            _edges.AddRange(added);
            _controls += controls;
        }
        catch
        {
            foreach (string item in names)
            {
                _names.Remove(item);
            }

            _factories.RemoveRange(offset, _factories.Count - offset);
            _stages.RemoveRange(offset, _stages.Count - offset);
            _gates.RemoveRange(offset, _gates.Count - offset);
            _edges.RemoveRange(oldEdges, _edges.Count - oldEdges);
            throw;
        }

        return remap[template.Output];
    }

    internal CpuDefinition Freeze()
    {
        VerifyOpen();
        _closed = true;
        bool[] reachable = new bool[_factories.Count];
        var pending = new Queue<int>();
        reachable[0] = true;
        pending.Enqueue(0);
        while (pending.TryDequeue(out int before))
        {
            foreach (PipelineDependency edge in _edges.Where(edge => edge.Before == before))
            {
                if (!reachable[edge.After])
                {
                    reachable[edge.After] = true;
                    pending.Enqueue(edge.After);
                }
            }
        }

        if (reachable.Any(value => !value))
        {
            throw new InvalidOperationException("All nodes must be rooted at Input.");
        }

        return new CpuDefinition(_factories.ToArray(), new PipelineTemplate(_stages.ToArray(), _edges.ToArray(), _budget), _gates.ToArray(), _budget);
    }

    internal void Close() => _closed = true;

    private int Add(string name, int[] inputs, CpuCondition condition, CpuNodeFactory factory, PipelineJoin join = PipelineJoin.All)
    {
        VerifyOpen();
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        VerifyCondition(condition);
        if (_names.Contains(name))
        {
            throw new ArgumentException("Duplicate stage name.", nameof(name));
        }

        int output = _factories.Count;
        var edges = inputs.Select(input => new PipelineDependency(input, output)).ToHashSet();
        if (condition.Owner is not null)
        {
            edges.Add(new PipelineDependency(condition.Stage, output, condition.Selected ? PipelineCondition.True : PipelineCondition.False));
        }

        int controls = edges.Count > 1 ? 1 : 0;
        if (checked(output + 1) > _budget.MaxStages || checked(_edges.Count + edges.Count) > _budget.MaxEdges || checked(_controls + controls) > _budget.MaxControls)
        {
            throw new InvalidOperationException("CPU pipeline logical capacity exceeded.");
        }

        int oldEdges = _edges.Count;
        try
        {
            _names.Add(name);
            _factories.Add(factory);
            _stages.Add(new PipelineStageDefinition(new LogicalStageKey(name), join));
            _gates.Add([]);
            _edges.AddRange(edges);
            _controls += controls;
        }
        catch
        {
            _names.Remove(name);
            if (_factories.Count > output)
            {
                _factories.RemoveAt(output);
            }

            if (_stages.Count > output)
            {
                _stages.RemoveAt(output);
            }

            if (_gates.Count > output)
            {
                _gates.RemoveAt(output);
            }

            _edges.RemoveRange(oldEdges, _edges.Count - oldEdges);
            throw;
        }

        return output;
    }

    private void VerifyCondition(CpuCondition condition)
    {
        if (condition.Owner is not null && (condition.Owner != Owner || (uint)condition.Stage >= (uint)_factories.Count))
        {
            throw new ArgumentException("Foreign condition.", nameof(condition));
        }
    }

    private void VerifyOpen()
    {
        if (_closed)
        {
            throw new InvalidOperationException("Construction is closed.");
        }
    }
}

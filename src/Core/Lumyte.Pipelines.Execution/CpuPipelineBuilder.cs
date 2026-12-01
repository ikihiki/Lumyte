namespace Lumyte.Pipelines.Execution;

/// <summary>Constructs typed CPU work declarations and lowers logical control to a direct Core plan. Not thread safe.</summary>
/// <typeparam name="TInput">The borrowed managed input type.</typeparam>
public sealed class CpuPipelineBuilder<TInput> : IDisposable
{
    private readonly object _owner = new();
    private readonly CpuPipelineModule _module;
    private readonly string _name;
    private readonly PipelineBudget _budget;
    private readonly CpuSlot<TInput> _input;
    private readonly List<CpuNode> _nodes = [];
    private readonly List<ICpuSlot> _slots = [];
    private readonly List<PipelineStageDefinition> _definitions = [];
    private readonly List<PipelineDependency> _dependencies = [];
    private readonly HashSet<string> _names = new(StringComparer.Ordinal);
    private int _controls;
    private bool _closed;

    internal CpuPipelineBuilder(CpuPipelineModule module, string name, PipelineBudget? budget)
    {
        _module = module;
        _name = name;
        _budget = budget ?? new PipelineBudget();
        ArgumentOutOfRangeException.ThrowIfNegative(_budget.MaxStages);
        ArgumentOutOfRangeException.ThrowIfNegative(_budget.MaxEdges);
        ArgumentOutOfRangeException.ThrowIfNegative(_budget.MaxControls);
        if (_budget.MaxStages == 0)
        {
            throw new InvalidOperationException("The logical input node requires stage capacity.");
        }

        _input = new CpuSlot<TInput>(_owner, 0);
        _slots.Add(_input);
        _nodes.Add(new CpuInputNode<TInput>(_input));
        _definitions.Add(new PipelineStageDefinition(new LogicalStageKey("Input")));
        _names.Add("Input");
    }

    /// <summary>Gets the typed logical input value. Identity input-to-output programs are supported.</summary>
    public CpuValue<TInput> Input => new(_input);

    /// <summary>Declares a synchronous unary CPU operation; does not invoke it.</summary>
    /// <typeparam name="T">The input type.</typeparam>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="name">The unique stage name.</param>
    /// <param name="input">A local typed value.</param>
    /// <param name="operation">Borrowed finite CPU operation.</param>
    /// <param name="condition">An optional local branch port.</param>
    /// <returns>The typed result handle.</returns>
    public CpuValue<TResult> Stage<T, TResult>(string name, CpuValue<T> input, Func<T, TResult> operation, CpuCondition condition = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        CpuSlot<T> source = Verify(input);
        return Append<TResult>(name, [source.Stage], condition, slot => new CpuUnaryNode<T, TResult>(source, slot, operation));
    }

    /// <summary>Declares a synchronous binary CPU operation; repeating one input reads its producer once.</summary>
    /// <typeparam name="TLeft">The first input type.</typeparam>
    /// <typeparam name="TRight">The second input type.</typeparam>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="name">The unique stage name.</param>
    /// <param name="left">The first argument.</param>
    /// <param name="right">The second argument.</param>
    /// <param name="operation">Borrowed finite CPU operation.</param>
    /// <param name="condition">An optional local branch port.</param>
    /// <returns>The typed result handle.</returns>
    public CpuValue<TResult> Stage<TLeft, TRight, TResult>(string name, CpuValue<TLeft> left, CpuValue<TRight> right, Func<TLeft, TRight, TResult> operation, CpuCondition condition = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        CpuSlot<TLeft> first = Verify(left);
        CpuSlot<TRight> second = Verify(right);
        return Append<TResult>(name, [first.Stage, second.Stage], condition, slot => new CpuBinaryNode<TLeft, TRight, TResult>(first, second, slot, operation));
    }

    /// <summary>Declares a unary asynchronous CPU workflow; normal awaits return to Execution.</summary>
    /// <typeparam name="T">The input type.</typeparam>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="name">The unique stage name.</param>
    /// <param name="input">A local typed value.</param>
    /// <param name="operation">Borrowed asynchronous CPU operation; do not use async void or detached work.</param>
    /// <param name="condition">An optional local branch port.</param>
    /// <returns>The typed result handle.</returns>
    public CpuValue<TResult> StageAsync<T, TResult>(string name, CpuValue<T> input, Func<T, CancellationToken, ValueTask<TResult>> operation, CpuCondition condition = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        CpuSlot<T> source = Verify(input);
        return Append<TResult>(name, [source.Stage], condition, slot => new CpuAsyncUnaryNode<T, TResult>(source, slot, operation));
    }

    /// <summary>Declares a binary asynchronous CPU workflow with ordered typed arguments.</summary>
    /// <typeparam name="TLeft">The first input type.</typeparam>
    /// <typeparam name="TRight">The second input type.</typeparam>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="name">The unique stage name.</param>
    /// <param name="left">The first argument.</param>
    /// <param name="right">The second argument.</param>
    /// <param name="operation">Borrowed asynchronous CPU operation.</param>
    /// <param name="condition">An optional local branch port.</param>
    /// <returns>The typed result handle.</returns>
    public CpuValue<TResult> StageAsync<TLeft, TRight, TResult>(string name, CpuValue<TLeft> left, CpuValue<TRight> right, Func<TLeft, TRight, CancellationToken, ValueTask<TResult>> operation, CpuCondition condition = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        CpuSlot<TLeft> first = Verify(left);
        CpuSlot<TRight> second = Verify(right);
        return Append<TResult>(name, [first.Stage, second.Stage], condition, slot => new CpuAsyncBinaryNode<TLeft, TRight, TResult>(first, second, slot, operation));
    }

    /// <summary>Adds an explicit boolean control node with true and false ports.</summary>
    /// <param name="name">The unique control name.</param>
    /// <param name="decision">The typed local boolean value.</param>
    /// <returns>Owner-bound conditional ports.</returns>
    public CpuBranch Branch(string name, CpuValue<bool> decision)
    {
        CpuSlot<bool> source = Verify(decision);
        PipelineDependency[] edges = Begin(name, [source.Stage], default);
        int stage = _nodes.Count;
        _nodes.Add(new CpuBranchNode(source));
        Commit(name, edges, PipelineJoin.All);
        return new CpuBranch(_owner, stage);
    }

    /// <summary>Merges exactly one available typed branch result after both producers terminate.</summary>
    /// <typeparam name="T">The shared result type.</typeparam>
    /// <param name="name">The unique merge name.</param>
    /// <param name="left">The first candidate.</param>
    /// <param name="right">The second candidate; the same handle is rejected.</param>
    /// <returns>The selected result; both available faults and neither available remains skipped.</returns>
    public CpuValue<T> Merge<T>(string name, CpuValue<T> left, CpuValue<T> right)
    {
        CpuSlot<T> first = Verify(left);
        CpuSlot<T> second = Verify(right);
        if (ReferenceEquals(first, second))
        {
            throw new ArgumentException("Merge requires distinct candidates.", nameof(right));
        }

        return Append<T>(name, [first.Stage, second.Stage], default, slot => new CpuMergeNode<T>(first, second, slot), PipelineJoin.Any);
    }

    /// <summary>Freezes this scope once and registers a one-shot program. All declared nodes remain included.</summary>
    /// <typeparam name="TOutput">The selected output type.</typeparam>
    /// <param name="output">The local output value; unavailable conditional output faults rather than returning default.</param>
    /// <returns>A program independent of this scope's subsequent disposal.</returns>
    public CompiledCpuPipeline<TInput, TOutput> Build<TOutput>(CpuValue<TOutput> output)
    {
        CpuSlot<TOutput> selected = Verify(output);
        var plan = new CompiledPipelinePlan(_definitions.ToArray(), _dependencies.ToArray(), _budget);
        var program = new CompiledCpuPipeline<TInput, TOutput>(_name, plan, _input, selected, _nodes.ToArray(), _slots.ToArray());
        _module.Finish(program);
        _closed = true;
        return program;
    }

    /// <summary>Closes an abandoned scope, or leaves an already built program untouched.</summary>
    public void Dispose()
    {
        if (!_closed)
        {
            _closed = true;
            _module.Finish(null);
        }
    }

    private CpuValue<T> Append<T>(string name, ReadOnlySpan<int> inputs, CpuCondition condition, Func<CpuSlot<T>, CpuNode> create, PipelineJoin join = PipelineJoin.All)
    {
        PipelineDependency[] edges = Begin(name, inputs, condition);
        var slot = new CpuSlot<T>(_owner, _nodes.Count);
        CpuNode node = create(slot);
        _slots.Add(slot);
        _nodes.Add(node);
        Commit(name, edges, join);
        return new CpuValue<T>(slot);
    }

    private PipelineDependency[] Begin(string name, ReadOnlySpan<int> inputs, CpuCondition condition)
    {
        VerifyOpen();
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (_names.Contains(name))
        {
            throw new ArgumentException("Duplicate stage name.", nameof(name));
        }

        if (condition.Owner is not null && condition.Owner != _owner)
        {
            throw new ArgumentException("Foreign branch condition.", nameof(condition));
        }

        Span<PipelineDependency> pending = stackalloc PipelineDependency[3];
        int count = 0;
        foreach (int input in inputs)
        {
            var edge = new PipelineDependency(input, _nodes.Count);
            if (!pending[..count].Contains(edge))
            {
                pending[count++] = edge;
            }
        }

        if (condition.Owner is not null)
        {
            pending[count++] = new PipelineDependency(condition.Stage, _nodes.Count, condition.Selected ? PipelineCondition.True : PipelineCondition.False);
        }

        if (_nodes.Count >= _budget.MaxStages || count > _budget.MaxEdges - _dependencies.Count || (count > 1 && _controls >= _budget.MaxControls))
        {
            throw new InvalidOperationException("CPU pipeline logical capacity exceeded.");
        }

        return pending[..count].ToArray();
    }

    private void Commit(string name, PipelineDependency[] edges, PipelineJoin join)
    {
        _definitions.Add(new PipelineStageDefinition(new LogicalStageKey(name), join));
        _dependencies.AddRange(edges);
        _names.Add(name);
        _controls += edges.Length > 1 ? 1 : 0;
    }

    private CpuSlot<T> Verify<T>(CpuValue<T> value)
    {
        VerifyOpen();
        CpuSlot<T>? slot = value.Slot;
        if (slot?.Owner != _owner)
        {
            throw new ArgumentException("Default or foreign CPU value.", nameof(value));
        }

        return slot;
    }

    private void VerifyOpen()
    {
        _module.VerifyMutable();
        if (_closed)
        {
            throw new InvalidOperationException("CPU construction scope is built or disposed.");
        }
    }
}

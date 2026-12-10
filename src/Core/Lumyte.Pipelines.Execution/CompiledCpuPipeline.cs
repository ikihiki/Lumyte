using System.Threading.Tasks.Sources;
using Lumyte.Execution;

namespace Lumyte.Pipelines.Execution;

/// <summary>A one-shot typed CPU program whose root and private stages execute through the borrowed Execution runtime.</summary>
/// <typeparam name="TInput">The borrowed managed input type.</typeparam>
/// <typeparam name="TOutput">The selected managed result type.</typeparam>
public sealed class CompiledCpuPipeline<TInput, TOutput> : IDisposable, IValueTaskSource<TOutput>
{
    private readonly object _gate = new();
    private readonly CompiledPipelinePlan<CpuExecutionEnvironment> _plan;
    private readonly CpuSlot<TInput> _input;
    private readonly CpuSlot<TOutput> _output;
    private readonly CpuNode[] _nodes;
    private readonly CpuDispatchDefinition _dispatch;
    private readonly CpuBoundaryRunner?[] _boundaries;
    private readonly ICpuSlot[] _slots;
    private readonly CpuProgramRegistration<TInput, TOutput> _root;
    private Action? _release;
    private IValueTaskSource<CpuOutcome<TOutput>>? _source;
    private CpuOutcome<TOutput> _outcome;
    private int _state;

    internal CompiledCpuPipeline(string name, CompiledPipelinePlan<CpuExecutionEnvironment> plan, CpuSlot<TInput> input, CpuSlot<TOutput> output, CpuNode[] nodes, ICpuSlot[] slots, CpuProgramRegistration<TInput, TOutput> root, Action? release, IReadOnlyList<CpuSubPipelineInfo> groups, int logicalStageCount, CpuDispatchDefinition dispatch, CpuBoundaryRunner?[] boundaries)
    {
        StageCount = logicalStageCount;
        Name = name;
        _plan = plan;
        _input = input;
        _output = output;
        _nodes = nodes;
        _dispatch = dispatch;
        _boundaries = boundaries;
        _slots = slots;
        _root = root;
        _release = release;
        SubPipelines = groups;
    }

    /// <summary>Gets the diagnostic program name.</summary>
    public string Name { get; }

    /// <summary>Gets the logical stage count, including input, branch and merge nodes.</summary>
    public int StageCount { get; }

    /// <summary>Gets physical parent-plan stages after outermost SingleCommand groups collapse; this is not a command-admission count.</summary>
    public int DispatchStageCount => _plan.StageCount;

    /// <summary>Gets immutable structural groups with definition-local stage and group identities.</summary>
    public IReadOnlyList<CpuSubPipelineInfo> SubPipelines { get; }

    internal IReadOnlyList<CpuNode> LogicalNodes => _nodes;

    internal IReadOnlyList<CpuBoundaryRunner?> Boundaries => _boundaries;

    /// <summary>Claims one root submission, even when admission is rejected or canceled. Observe the returned result exactly once.</summary>
    /// <param name="input">Borrowed typed input carried only by the admission payload until root entry.</param>
    /// <param name="cancellationToken">Pre-entry and cooperative cancellation; started work still drains.</param>
    /// <returns>The actual root source-backed result; no task bridge reclassifies faulted cancellation exceptions.</returns>
    public ValueTask<TOutput> ExecuteAsync(TInput input, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_state == 5, this);
            if (_state != 0)
            {
                throw new InvalidOperationException("A CPU program can execute only once.");
            }

            _state = 1;
            CommandEnqueueStatus status;
            try
            {
                status = _root.Enqueue(this, input, out _source, cancellationToken);
            }
            catch
            {
                _state = 4;
                throw;
            }

            if (status == CommandEnqueueStatus.Accepted)
            {
                _state = 2;
                return new ValueTask<TOutput>(this, 0);
            }

            _state = 4;
            return status switch
            {
                CommandEnqueueStatus.Canceled => ValueTask.FromCanceled<TOutput>(cancellationToken),
                CommandEnqueueStatus.QueueFull => ValueTask.FromException<TOutput>(new ExecutionQueueFullException("CPU root capacity is exhausted.")),
                _ => ValueTask.FromException<TOutput>(new InvalidOperationException("CPU root admission is closed.")),
            };
        }
    }

    /// <summary>Disposes before submission or after root result observation; rejects active or completed-but-unobserved accepted roots.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_state is 1 or 2 or 3)
            {
                throw new InvalidOperationException("Observe the actual root result before disposal.");
            }

            if (_state != 5)
            {
                _plan.Dispose();
                Clear();
                _state = 5;
                Interlocked.Exchange(ref _release, null)?.Invoke();
            }
        }
    }

    /// <inheritdoc/>
    TOutput IValueTaskSource<TOutput>.GetResult(short token)
    {
        IValueTaskSource<CpuOutcome<TOutput>> source;
        lock (_gate)
        {
            source = Source(token);
            if (source.GetStatus(0) == ValueTaskSourceStatus.Pending)
            {
                throw new InvalidOperationException("The actual root result is pending.");
            }

            _state = 3;
        }

        try
        {
            CpuOutcome<TOutput> outcome = source.GetResult(0);
            return outcome.GetValue();
        }
        finally
        {
            lock (_gate)
            {
                _source = null;
                _outcome = default;
                Clear();
                _state = 4;
            }
        }
    }

    /// <inheritdoc/>
    ValueTaskSourceStatus IValueTaskSource<TOutput>.GetStatus(short token)
    {
        lock (_gate)
        {
            ValueTaskSourceStatus status = Source(token).GetStatus(0);
            return status == ValueTaskSourceStatus.Succeeded ? _outcome.Status : status;
        }
    }

    /// <inheritdoc/>
    void IValueTaskSource<TOutput>.OnCompleted(Action<object?> continuation, object? state, short token, ValueTaskSourceOnCompletedFlags flags)
    {
        IValueTaskSource<CpuOutcome<TOutput>> source;
        lock (_gate)
        {
            source = Source(token);
        }

        source.OnCompleted(continuation, state, 0, flags);
    }

    internal bool BelongsTo(CpuProgramRegistration<TInput, TOutput> root) => ReferenceEquals(_root, root);

    internal async ValueTask<CpuOutcome<TOutput>> RunRootAsync(TInput input, CancellationToken cancellationToken)
    {
        SynchronizationContext scheduler = SynchronizationContext.Current ?? throw new InvalidOperationException("The root must enter Execution's CPU workflow context.");
        _input.Set(input);
        var context = new CpuExecutionContext(scheduler, cancellationToken);
        var environment = new CpuExecutionEnvironment(context);
        var scopes = new CpuExecutionEnvironment[SubPipelines.Count];
        foreach (CpuSubPipelineInfo group in SubPipelines)
        {
            scopes[group.Id] = new CpuExecutionEnvironment(context, group.ParentId is int parent ? scopes[parent] : environment, scopeId: group.Id);
        }

        ValueTask work = _plan.ExecuteAsync(new StageExecutor(_nodes, _dispatch, _boundaries, scopes, SubPipelines), environment, cancellationToken);
        try
        {
            await work;
        }
        catch (Exception error)
        {
            _outcome = new CpuOutcome<TOutput>(error, work.IsCanceled);
            return _outcome;
        }

        try
        {
            _outcome = new CpuOutcome<TOutput>(_output.Get());
        }
        catch (Exception error)
        {
            _outcome = new CpuOutcome<TOutput>(error, false);
        }

        return _outcome;
    }

    private IValueTaskSource<CpuOutcome<TOutput>> Source(short token)
    {
        if (token != 0 || _state != 2 || _source is null)
        {
            throw new InvalidOperationException("Observe an accepted CPU program result exactly once with token zero.");
        }

        return _source;
    }

    private void Clear()
    {
        foreach (ICpuSlot slot in _slots)
        {
            slot.Clear();
        }

        foreach (CpuBoundaryRunner? boundary in _boundaries)
        {
            boundary?.Clear();
        }

        foreach (CpuNode node in _nodes)
        {
            node.Clear();
        }
    }

    private sealed class StageExecutor(CpuNode[] nodes, CpuDispatchDefinition dispatch, CpuBoundaryRunner?[] boundaries, CpuExecutionEnvironment[] scopes, IReadOnlyList<CpuSubPipelineInfo> groups) : IPipelineEnvironmentExecutor<CpuExecutionEnvironment>
    {
        public void EnterBoundary(LogicalStageKey key, int callSiteId, CpuExecutionEnvironment environment, PipelineStageCompletionToken completion)
        {
            CpuBoundaryRunner boundary = boundaries[callSiteId] ?? throw new InvalidOperationException("Missing compiled CPU boundary.");
            boundary.Begin(dispatch.BoundaryParent(callSiteId) is int parent ? scopes[parent] : environment, completion);
        }

        public void Start(LogicalStageKey key, int callSiteId, CpuExecutionEnvironment environment, PipelineStageCompletionToken completion)
        {
            int logical = dispatch.LogicalStage(callSiteId);
            CpuExecutionEnvironment selected = environment;
            foreach (CpuSubPipelineInfo group in groups)
            {
                if (group.Stages.Contains(logical))
                {
                    selected = scopes[group.Id];
                }
            }

            nodes[logical].Execute(selected, completion);
        }
    }
}

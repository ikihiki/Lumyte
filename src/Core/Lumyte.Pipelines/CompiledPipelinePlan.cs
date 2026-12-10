namespace Lumyte.Pipelines;

/// <summary>A one-shot prestart executable logical graph that owns all execution state.</summary>
public sealed class CompiledPipelinePlan : IDisposable, IPipelineCompletionSink
{
    private readonly object _gate = new();
    private readonly PipelineStageDefinition[] _specs;
    private readonly StageRecord[] _stages;
    private readonly PipelineDependency[] _edges;
    private readonly byte[] _status;
    private readonly bool[] _ports;
    private readonly int[] _remaining;
    private readonly int[] _matches;
    private readonly int[] _required;
    private readonly Queue<int> _ready;
    private readonly Queue<int> _ended;
    private readonly Queue<int> _cleanup;
    private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IInvocation? _invocation;
    private CancellationTokenRegistration _registration;
    private Exception? _failure;
    private bool _claimed;
    private bool _disposed;
    private bool _draining;
    private bool _canceled;
    private bool _registrationReady;
    private bool _finished;
    private int _active;
    private int _terminal;

    /// <summary>Initializes a new instance of the <see cref="CompiledPipelinePlan"/> class by validating and snapshotting caller data.</summary>
    /// <remarks>Keep input spans unchanged until this constructor exits. Subsequent caller-array changes are isolated.</remarks>
    /// <param name="stages">Logical call-site descriptors; position is the stage and end-notification identity.</param>
    /// <param name="dependencies">Directed Before-to-After conditions.</param>
    /// <param name="budget">Finite capacities checked before graph copies and execution storage, or defaults.</param>
    public CompiledPipelinePlan(ReadOnlySpan<PipelineStageDefinition> stages, ReadOnlySpan<PipelineDependency> dependencies, PipelineBudget? budget = null)
        : this(PipelineDefinition.Create(stages, dependencies, budget))
    {
    }

    /// <summary>Initializes a new instance of the <see cref="CompiledPipelinePlan"/> class using reusable immutable metadata.</summary>
    /// <param name="template">Immutable definition; never executed or modified by this constructor.</param>
    /// <param name="budget">Capacities rechecked for this plan, or defaults.</param>
    public CompiledPipelinePlan(PipelineTemplate template, PipelineBudget? budget = null)
        : this(PipelineDefinition.FromTemplate(template, budget))
    {
    }

    private CompiledPipelinePlan(PipelineDefinition definition)
    {
        _specs = definition.Stages;
        _edges = definition.Dependencies;
        _stages = new StageRecord[_specs.Length];
        _status = new byte[_specs.Length];
        _ports = new bool[_specs.Length];
        _ready = new Queue<int>(_specs.Length);
        _ended = new Queue<int>(_specs.Length);
        _cleanup = new Queue<int>(_specs.Length);
        int[] incoming = definition.Incoming;
        int controls = definition.ControlCount;
        _remaining = new int[controls];
        _matches = new int[controls];
        _required = new int[controls];
        int control = 0;
        int begin = 0;
        for (int i = 0; i < _stages.Length; i++)
        {
            int index = incoming[i] > 1 ? control++ : -1;
            _stages[i] = new StageRecord(begin, index);
            if (index >= 0)
            {
                _remaining[index] = incoming[i];
                _required[index] = incoming[i];
            }

            while (begin < _edges.Length && _edges[begin].Before == i)
            {
                begin++;
            }

            if (incoming[i] == 0)
            {
                _ready.Enqueue(i);
            }
        }
    }

    /// <summary>Gets the number of flattened call sites.</summary>
    public int StageCount => _stages.Length;

    /// <summary>Claims execution once, including cancellation or failure. Never disposes the borrowed executor.</summary>
    /// <typeparam name="TContext">The strongly typed input type.</typeparam>
    /// <param name="executor">The external dispatcher and work implementation.</param>
    /// <param name="context">Typed state retained only until all started stages terminate.</param>
    /// <param name="cancellationToken">Suppresses pending normal starts without aborting started work.</param>
    /// <returns>Completion after all started work and eligible cleanup have drained. First fault wins over cancellation.</returns>
    public ValueTask ExecuteAsync<TContext>(IPipelineStageExecutor<TContext> executor, TContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(executor);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_claimed)
            {
                throw new InvalidOperationException("A compiled plan can execute only once.");
            }

            _claimed = true;
            _invocation = new Invocation<TContext>(executor, context);
            _canceled = cancellationToken.IsCancellationRequested;
        }

        CancellationTokenRegistration registration = cancellationToken.UnsafeRegister(static state => ((CompiledPipelinePlan)state!).Cancel(), this);
        lock (_gate)
        {
            _registration = registration;
            _registrationReady = true;
        }

        Drain();
        return new ValueTask(_completion.Task);
    }

    /// <summary>Disposes an unstarted or fully drained plan. Rejects execution in progress; never waits.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_claimed && !_completion.Task.IsCompleted)
            {
                throw new InvalidOperationException("Execution is still draining.");
            }

            _disposed = true;
        }
    }

    /// <inheritdoc/>
    bool IPipelineCompletionSink.End(int stage, Exception? error, bool canceled, bool port) => End(stage, error, canceled, port);

    internal bool End(int stage, Exception? error, bool canceled, bool port)
    {
        lock (_gate)
        {
            if (_status[stage] != 1)
            {
                return false;
            }

            _status[stage] = error is not null ? (byte)3 : canceled ? (byte)4 : (byte)2;
            _ports[stage] = port;
            _failure ??= error;
            _canceled |= canceled;
            _active--;
            _ended.Enqueue(stage);
        }

        Drain();
        return true;
    }

    private void Cancel()
    {
        lock (_gate)
        {
            _canceled = true;
        }

        Drain();
    }

    private void Drain()
    {
        lock (_gate)
        {
            if (_draining || _finished || !_registrationReady)
            {
                return;
            }

            _draining = true;
        }

        while (true)
        {
            int start = -1;
            IInvocation? invocation;
            lock (_gate)
            {
                while (_ended.TryDequeue(out int ended))
                {
                    Propagate(ended);
                }

                while (_ready.TryDequeue(out int ready))
                {
                    PipelineStageDefinition spec = _specs[ready];
                    if (spec.Cleanup && _active != 0 && (_failure is not null || _canceled))
                    {
                        _cleanup.Enqueue(ready);
                        continue;
                    }

                    if (!spec.Cleanup && (_failure is not null || _canceled))
                    {
                        Skip(ready);
                        continue;
                    }

                    start = ready;
                    break;
                }

                if (start < 0 && _active == 0 && _cleanup.TryDequeue(out int cleanup))
                {
                    start = cleanup;
                }

                if (start >= 0)
                {
                    _status[start] = 1;
                    _active++;
                }
                else if (_ended.Count != 0)
                {
                    continue;
                }
                else
                {
                    _draining = false;
                    if (_terminal != _stages.Length)
                    {
                        return;
                    }

                    _finished = true;
                    _invocation = null;
                }

                invocation = _invocation;
            }

            if (start < 0)
            {
                Finish();
                return;
            }

            try
            {
                invocation!.Start(_specs[start].Key, start, new PipelineStageCompletionToken(this, start));
            }
            catch (Exception error)
            {
                lock (_gate)
                {
                    _failure ??= error;
                }

                End(start, error, false, false);
            }
        }
    }

    private void Finish()
    {
        // Never hold the graph lock while waiting for an in-flight cancellation callback.
        // Dispose detects a callback disposing its own registration without self-waiting.
        _registration.Dispose();
        if (_failure is not null)
        {
            _completion.TrySetException(_failure);
        }
        else if (_canceled)
        {
            _completion.TrySetCanceled(new CancellationToken(true));
        }
        else
        {
            _completion.TrySetResult();
        }
    }

    private void Propagate(int stage)
    {
        _terminal++;
        int end = stage + 1 < _stages.Length ? _stages[stage + 1].SuccessorBegin : _edges.Length;
        for (int i = _stages[stage].SuccessorBegin; i < end; i++)
        {
            PipelineDependency edge = _edges[i];
            bool match = edge.Condition == PipelineCondition.Always || (_status[stage] == 2 && (edge.Condition == PipelineCondition.Success || (edge.Condition == PipelineCondition.True ? _ports[stage] : !_ports[stage])));
            int control = _stages[edge.After].ControlIndex;
            if (control >= 0)
            {
                _matches[control] += match ? 1 : 0;
                if (--_remaining[control] != 0)
                {
                    continue;
                }

                match = _specs[edge.After].Join == PipelineJoin.All ? _matches[control] == _required[control] : _matches[control] != 0;
            }

            if (match)
            {
                _ready.Enqueue(edge.After);
            }
            else
            {
                Skip(edge.After);
            }
        }
    }

    private void Skip(int stage)
    {
        _status[stage] = 5;
        _ended.Enqueue(stage);
    }

    private sealed class Invocation<TContext>(IPipelineStageExecutor<TContext> executor, TContext context) : IInvocation
    {
        public void Start(LogicalStageKey key, int stage, PipelineStageCompletionToken completion) => executor.Start(key, stage, context, completion);
    }
}

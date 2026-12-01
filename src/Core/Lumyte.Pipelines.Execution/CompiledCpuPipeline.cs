using System.Threading.Tasks.Sources;
using Lumyte.Execution;

namespace Lumyte.Pipelines.Execution;

/// <summary>A one-shot typed CPU program whose root and private stages execute through the borrowed Execution runtime.</summary>
/// <typeparam name="TInput">The borrowed managed input type.</typeparam>
/// <typeparam name="TOutput">The selected managed result type.</typeparam>
public sealed class CompiledCpuPipeline<TInput, TOutput> : IDisposable, IValueTaskSource<TOutput>, ICpuProgram
{
    private readonly object _gate = new();
    private readonly CompiledPipelinePlan _plan;
    private readonly CpuSlot<TInput> _input;
    private readonly CpuSlot<TOutput> _output;
    private readonly CpuNode[] _nodes;
    private readonly ICpuSlot[] _slots;
    private readonly WorkflowPort<RootCommand, CpuOutcome<TOutput>> _root = new();
    private IValueTaskSource<CpuOutcome<TOutput>>? _source;
    private CpuOutcome<TOutput> _outcome;
    private int _state;

    internal CompiledCpuPipeline(string name, CompiledPipelinePlan plan, CpuSlot<TInput> input, CpuSlot<TOutput> output, CpuNode[] nodes, ICpuSlot[] slots)
    {
        Name = name;
        _plan = plan;
        _input = input;
        _output = output;
        _nodes = nodes;
        _slots = slots;
    }

    /// <summary>Gets the diagnostic program name.</summary>
    public string Name { get; }

    /// <summary>Gets the logical stage count, including input, branch and merge nodes.</summary>
    public int StageCount => _plan.StageCount;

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
            var command = new RootCommand(this, input);
            CommandEnqueueStatus status;
            try
            {
                status = _root.Enqueue(in command, out _source, cancellationToken);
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

    /// <inheritdoc/>
    void ICpuProgram.Declare(ModuleBuilder builder, string prefix)
    {
        builder.Workflow<RootCommand, CpuOutcome<TOutput>, RootHandler>(prefix + "/root", new RootHandler(), _root);
        for (int i = 0; i < _nodes.Length; i++)
        {
            _nodes[i].Declare(builder, prefix + "/n" + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    private async ValueTask<CpuOutcome<TOutput>> RunRootAsync(TInput input, CancellationToken cancellationToken)
    {
        SynchronizationContext scheduler = SynchronizationContext.Current ?? throw new InvalidOperationException("The root must enter Execution's CPU workflow context.");
        _input.Set(input);
        var context = new CpuExecutionContext(scheduler, cancellationToken);
        ValueTask work = _plan.ExecuteAsync(new StageExecutor(_nodes), context, cancellationToken);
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

        foreach (CpuNode node in _nodes)
        {
            node.Clear();
        }
    }

    private readonly record struct RootCommand(CompiledCpuPipeline<TInput, TOutput> Program, TInput Input);

    private sealed class RootHandler : IWorkflowHandler<RootCommand, CpuOutcome<TOutput>>
    {
        public ValueTask<CpuOutcome<TOutput>> ExecuteAsync(RootCommand command, CancellationToken cancellationToken) => command.Program.RunRootAsync(command.Input, cancellationToken);
    }

    private sealed class StageExecutor(CpuNode[] nodes) : IPipelineStageExecutor<CpuExecutionContext>
    {
        public void Start(LogicalStageKey key, int callSiteId, CpuExecutionContext context, PipelineStageCompletionToken completion) => nodes[callSiteId].Queue(context, completion);
    }
}

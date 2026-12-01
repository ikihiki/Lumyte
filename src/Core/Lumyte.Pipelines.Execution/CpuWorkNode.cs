using System.Threading.Tasks.Sources;
using Lumyte.Execution;

namespace Lumyte.Pipelines.Execution;

internal abstract class CpuWorkNode<T>(CpuSlot<T> output, bool asynchronous) : CpuNode
{
    private readonly CommandPort<Command, T>? _commandPort = asynchronous ? null : new();
    private readonly WorkflowPort<Command, T>? _workflowPort = asynchronous ? new() : null;
    private IValueTaskSource<T>? _source;
    private int _observed;

    internal override void Declare(ModuleBuilder builder, string name)
    {
        if (_workflowPort is not null)
        {
            builder.Workflow<Command, T, AsyncHandler>(name, new AsyncHandler(), _workflowPort);
        }
        else
        {
            builder.Command<Command, T, SyncHandler>(name, new SyncHandler(), new WorkOptions { Target = WorkTarget.Cpu }, _commandPort);
        }
    }

    internal override void Clear()
    {
        _source = null;
        base.Clear();
    }

    private protected virtual T Invoke() => throw new InvalidOperationException("Not a synchronous node.");

    private protected virtual ValueTask<T> InvokeAsync(CancellationToken token) => throw new InvalidOperationException("Not an asynchronous node.");

    private protected override void Start()
    {
        var command = new Command(this);
        CommandEnqueueStatus status = _workflowPort is not null
            ? _workflowPort.Enqueue(in command, out _source, Context.CancellationToken)
            : _commandPort!.Enqueue(in command, out _source, Context.CancellationToken);
        if (status == CommandEnqueueStatus.Accepted)
        {
            if (_source!.GetStatus(0) == ValueTaskSourceStatus.Pending)
            {
                _source.OnCompleted(static state => ((CpuWorkNode<T>)state!).Notify(), this, 0, ValueTaskSourceOnCompletedFlags.None);
            }
            else
            {
                Notify();
            }
        }
        else if (status == CommandEnqueueStatus.Canceled)
        {
            Completion.TryCancel();
        }
        else
        {
            Completion.TryFail(status == CommandEnqueueStatus.QueueFull
                ? new ExecutionQueueFullException("CPU stage capacity is exhausted.")
                : new InvalidOperationException("CPU stage admission is closed."));
        }
    }

    private void Notify()
    {
        try
        {
            Context.Scheduler.Post(static state => ((CpuWorkNode<T>)state!).Observe(null), this);
        }
        catch (Exception error)
        {
            // The real root context cannot become terminal while this logical stage is pending.
            // If a completed notification cannot be posted, still release its accepted reservation.
            Observe(error);
        }
    }

    private void Observe(Exception? routingError)
    {
        IValueTaskSource<T> source = _source!;
        ValueTaskSourceStatus status = source.GetStatus(0);
        if (status == ValueTaskSourceStatus.Pending || Interlocked.CompareExchange(ref _observed, 1, 0) != 0)
        {
            return;
        }

        try
        {
            T value = source.GetResult(0);
            if (routingError is null)
            {
                output.Set(value);
                Completion.TryComplete();
            }
            else
            {
                Completion.TryFail(routingError);
            }
        }
        catch (Exception error)
        {
            if (status == ValueTaskSourceStatus.Canceled)
            {
                Completion.TryCancel();
            }
            else
            {
                Completion.TryFail(error);
            }
        }
        finally
        {
            _source = null;
        }
    }

    private readonly record struct Command(CpuWorkNode<T> Node);

    private sealed class SyncHandler : ICommandHandler<Command, T>
    {
        public T Execute(in Command command, in WorkContext context)
        {
            context.VerifyAccess();
            return command.Node.Invoke();
        }
    }

    private sealed class AsyncHandler : IWorkflowHandler<Command, T>
    {
        public ValueTask<T> ExecuteAsync(Command command, CancellationToken cancellationToken) => command.Node.InvokeAsync(cancellationToken);
    }
}

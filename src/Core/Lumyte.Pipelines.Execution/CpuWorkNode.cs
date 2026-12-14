using System.Threading.Tasks.Sources;
using Lumyte.Execution;

namespace Lumyte.Pipelines.Execution;

internal abstract class CpuWorkNode<T>(CpuSlot<T> output, bool asynchronous) : CpuNode
{
    private Endpoint _endpoint = new(asynchronous);
    private IValueTaskSource<T>? _source;
    private int _observed;

    internal override void Declare(ModuleBuilder builder, string name) => _endpoint.Declare(builder, name);

    internal override void BorrowEndpoint(CpuNode node) => _endpoint = ((CpuWorkNode<T>)node)._endpoint;

    internal override void Clear()
    {
        _source = null;
        base.Clear();
    }

    private protected virtual T Invoke() => throw new InvalidOperationException("Not a synchronous node.");

    private protected virtual ValueTask<T> InvokeAsync(CancellationToken token) => throw new InvalidOperationException("Not an asynchronous node.");

    private protected virtual void Publish(T value)
    {
        output.Set(value);
        Completion.TryComplete();
    }

    private protected override void StartInline()
    {
        if (asynchronous)
        {
            throw new InvalidOperationException("An asynchronous operation cannot run inline.");
        }

        Publish(Invoke());
    }

    private protected override void Start()
    {
        var command = new Command(this, _endpoint);
        CommandEnqueueStatus status = _endpoint.Workflow is not null
            ? _endpoint.Workflow.Enqueue(in command, out _source, Context.CancellationToken)
            : _endpoint.Command!.Enqueue(in command, out _source, Context.CancellationToken);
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
            Context.AbortPending();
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
                Publish(value);
            }
            else
            {
                Context.AbortPending();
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
                Context.AbortPending();
                Completion.TryFail(error);
            }
        }
        finally
        {
            _source = null;
        }
    }

    private readonly record struct Command(CpuWorkNode<T> Node, Endpoint Owner);

    private sealed class Endpoint(bool asyncWork)
    {
        internal CommandPort<Command, T>? Command { get; } = asyncWork ? null : new();

        internal WorkflowPort<Command, T>? Workflow { get; } = asyncWork ? new() : null;

        internal void Declare(ModuleBuilder builder, string name)
        {
            if (Workflow is not null)
            {
                builder.Workflow<Command, T, AsyncHandler>(name, new AsyncHandler(this), Workflow);
            }
            else
            {
                builder.Command<Command, T, SyncHandler>(name, new SyncHandler(this), new WorkOptions { Target = WorkTarget.Cpu }, Command);
            }
        }
    }

    private sealed class SyncHandler(Endpoint owner) : ICommandHandler<Command, T>
    {
        public T Execute(in Command command, in WorkContext context)
        {
            context.VerifyAccess();
            if (!ReferenceEquals(command.Owner, owner) || !ReferenceEquals(command.Node._endpoint, owner))
            {
                throw new InvalidOperationException("Foreign CPU instance endpoint.");
            }

            object? previousIdentity = CpuCommandContext.Identity;
            WorkContext? previousContext = CpuCommandContext.WorkContext;
            CpuCommandContext.Set(command.Node, context);
            try
            {
                return command.Node.Invoke();
            }
            finally
            {
                CpuCommandContext.Set(previousIdentity, previousContext);
            }
        }
    }

    private sealed class AsyncHandler(Endpoint owner) : IWorkflowHandler<Command, T>
    {
        public ValueTask<T> ExecuteAsync(Command command, CancellationToken cancellationToken)
        {
            if (!ReferenceEquals(command.Owner, owner) || !ReferenceEquals(command.Node._endpoint, owner))
            {
                throw new InvalidOperationException("Foreign CPU instance endpoint.");
            }

            return command.Node.InvokeAsync(cancellationToken);
        }
    }
}

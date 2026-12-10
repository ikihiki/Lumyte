using System.Threading.Tasks.Sources;
using Lumyte.Execution;

namespace Lumyte.Pipelines.Execution;

// Owns a command lease and closed-region hooks, never a logical operation or slot.
internal sealed class CpuBoundaryRunner(CompiledPipelinePlan<CpuExecutionEnvironment> plan, CpuNode[] members, int[] logicalIds, ICpuSlot export, IReadOnlyList<CpuSubPipelineInfo> groups)
{
    private Endpoint _endpoint = new();
    private IValueTaskSource<CpuInlineOutcome>? _source;
    private int _observed;
    private int _begun;
    private CpuExecutionEnvironment? _environment;
    private PipelineStageCompletionToken _completion;

    internal bool SourceObserved { get; private set; }

    internal bool IsStopping => _environment?.Context.IsStopping == true;

    private CpuExecutionContext Context => _environment!.Context;

    internal void Declare(ModuleBuilder builder, string name) => _endpoint.Declare(builder, name);

    internal void BorrowEndpoint(CpuBoundaryRunner runner) => _endpoint = runner._endpoint;

    internal void Clear()
    {
        plan.Dispose();
        _source = null;
        _environment = null;
        _completion = default;
    }

    internal void Begin(CpuExecutionEnvironment environment, PipelineStageCompletionToken completion)
    {
        if (Interlocked.Exchange(ref _begun, 1) != 0)
        {
            throw new InvalidOperationException("A CPU boundary can begin only once.");
        }

        _environment = environment;
        _completion = completion;
        try
        {
            Context.Scheduler.Post(static state => ((CpuBoundaryRunner)state!).StartSafely(), this);
        }
        catch (Exception error)
        {
            Context.AbortPending();
            completion.TryFail(error);
        }
    }

    private CpuInlineOutcome Invoke(in WorkContext workContext)
    {
        var commandEnvironment = new CpuExecutionEnvironment(Context, _environment, workContext);
        var environments = new Dictionary<int, CpuExecutionEnvironment>(groups.Count);
        foreach (CpuSubPipelineInfo group in groups)
        {
            environments.Add(group.Id, new CpuExecutionEnvironment(
                Context,
                group.ParentId is int parent && environments.TryGetValue(parent, out CpuExecutionEnvironment? ancestor) ? ancestor : commandEnvironment,
                workContext,
                group.Id));
        }

        // No external cancellation callback: only this real handler may drain the body.
        ValueTask work = plan.ExecuteAsync(new InlineExecutor(members, logicalIds, groups, environments), commandEnvironment);
        if (!work.IsCompleted)
        {
            throw new InvalidOperationException("A synchronous child plan did not finish inline.");
        }

        if (work.IsCanceled)
        {
            try
            {
                work.GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                return CpuInlineOutcome.Canceled;
            }
        }

        work.GetAwaiter().GetResult();
        return export.HasValue ? CpuInlineOutcome.Available : CpuInlineOutcome.Unavailable;
    }

    private void StartSafely()
    {
        try
        {
            Start();
        }
        catch (Exception error)
        {
            Context.AbortPending();
            _completion.TryFail(error);
        }
    }

    private void Start()
    {
        var command = new Command(this, _endpoint);
        CommandEnqueueStatus status = _endpoint.Port.Enqueue(in command, out _source, Context.CancellationToken);
        if (status == CommandEnqueueStatus.Accepted)
        {
            if (_source!.GetStatus(0) == ValueTaskSourceStatus.Pending)
            {
                _source.OnCompleted(static state => ((CpuBoundaryRunner)state!).Notify(), this, 0, ValueTaskSourceOnCompletedFlags.None);
            }
            else
            {
                Notify();
            }
        }
        else if (status == CommandEnqueueStatus.Canceled)
        {
            _completion.TryCancel();
        }
        else
        {
            Context.AbortPending();
            _completion.TryFail(status == CommandEnqueueStatus.QueueFull
                ? new ExecutionQueueFullException("CPU stage capacity is exhausted.")
                : new InvalidOperationException("CPU stage admission is closed."));
        }
    }

    private void Notify()
    {
        try
        {
            Context.Scheduler.Post(static state => ((CpuBoundaryRunner)state!).End(null), this);
        }
        catch (Exception error)
        {
            End(error);
        }
    }

    // Publish to the parent only after observing the actual command source.
    private void End(Exception? routingError)
    {
        IValueTaskSource<CpuInlineOutcome> source = _source!;
        ValueTaskSourceStatus status = source.GetStatus(0);
        if (status == ValueTaskSourceStatus.Pending || Interlocked.CompareExchange(ref _observed, 1, 0) != 0)
        {
            return;
        }

        try
        {
            CpuInlineOutcome value = ObserveSource(source);
            if (routingError is not null)
            {
                Context.AbortPending();
                _completion.TryFail(routingError);
            }
            else if (value == CpuInlineOutcome.Canceled)
            {
                _completion.TryCancel();
            }
            else
            {
                _completion.TryComplete(value == CpuInlineOutcome.Available);
            }
        }
        catch (Exception error)
        {
            if (status == ValueTaskSourceStatus.Canceled)
            {
                _completion.TryCancel();
            }
            else
            {
                Context.AbortPending();
                _completion.TryFail(error);
            }
        }
        finally
        {
            _source = null;
        }
    }

    private CpuInlineOutcome ObserveSource(IValueTaskSource<CpuInlineOutcome> source)
    {
        try
        {
            return source.GetResult(0);
        }
        finally
        {
            SourceObserved = true;
        }
    }

    private readonly record struct Command(CpuBoundaryRunner Runner, Endpoint Owner);

    private sealed class Endpoint
    {
        internal CommandPort<Command, CpuInlineOutcome> Port { get; } = new();

        internal void Declare(ModuleBuilder builder, string name) => builder.Command<Command, CpuInlineOutcome, Handler>(name, new Handler(this), new WorkOptions { Target = WorkTarget.Cpu }, Port);
    }

    private sealed class Handler(Endpoint owner) : ICommandHandler<Command, CpuInlineOutcome>
    {
        public CpuInlineOutcome Execute(in Command command, in WorkContext context)
        {
            context.VerifyAccess();
            if (!ReferenceEquals(command.Owner, owner) || !ReferenceEquals(command.Runner._endpoint, owner))
            {
                throw new InvalidOperationException("Foreign CPU boundary endpoint.");
            }

            object? previous = CpuCommandContext.Identity;
            WorkContext? previousContext = CpuCommandContext.WorkContext;
            CpuCommandContext.Set(command.Runner, context);
            try
            {
                return command.Runner.Invoke(in context);
            }
            finally
            {
                CpuCommandContext.Set(previous, previousContext);
            }
        }
    }

    private sealed class InlineExecutor(CpuNode[] nodes, int[] ids, IReadOnlyList<CpuSubPipelineInfo> scopes, Dictionary<int, CpuExecutionEnvironment> environments) : IPipelineEnvironmentExecutor<CpuExecutionEnvironment>
    {
        public void EnterBoundary(LogicalStageKey key, int callSiteId, CpuExecutionEnvironment environment, PipelineStageCompletionToken completion) => throw new InvalidOperationException("Nested scopes inherit the active command; no additional dispatch boundary is allowed.");

        public void Start(LogicalStageKey key, int callSiteId, CpuExecutionEnvironment commandEnvironment, PipelineStageCompletionToken completion)
        {
            if (commandEnvironment.Context.IsStopping)
            {
                completion.TryCancel();
                return;
            }

            CpuExecutionEnvironment environment = commandEnvironment;
            foreach (CpuSubPipelineInfo scope in scopes)
            {
                if (scope.Stages.Contains(ids[callSiteId]))
                {
                    environment = environments[scope.Id];
                }
            }

            nodes[callSiteId].Execute(environment, completion);
        }
    }
}

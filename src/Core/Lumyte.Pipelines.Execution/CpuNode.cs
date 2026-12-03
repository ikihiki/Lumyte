using Lumyte.Execution;

namespace Lumyte.Pipelines.Execution;

internal abstract class CpuNode
{
    private CpuExecutionContext? _context;
    private PipelineStageCompletionToken _completion;

    internal CpuExecutionEnvironment? Environment { get; private set; }

    internal bool IsStopping => _context?.IsStopping == true;

    internal ICpuSlot[] Activation { get; set; } = [];

    private protected CpuExecutionContext Context => _context!;

    private protected PipelineStageCompletionToken Completion => _completion;

    internal void Execute(CpuExecutionEnvironment environment, PipelineStageCompletionToken completion)
    {
        Environment = environment;
        environment.Dispatch(this, completion);
    }

    internal virtual void BorrowEndpoint(CpuNode node)
    {
    }

    internal virtual void Declare(ModuleBuilder builder, string name)
    {
    }

    internal void Queue(CpuExecutionContext context, PipelineStageCompletionToken completion)
    {
        _context = context;
        _completion = completion;
        try
        {
            context.Scheduler.Post(static state => ((CpuNode)state!).Dispatch(), this);
        }
        catch (Exception error)
        {
            context.AbortPending();
            completion.TryFail(error);
        }
    }

    internal virtual void Clear()
    {
        Environment = null;
        _context = null;
        _completion = default;
    }

    internal void RunInline(CpuExecutionContext context, PipelineStageCompletionToken completion)
    {
        _context = context;
        _completion = completion;
        Dispatch(true);
    }

    private protected virtual void StartInline() => Start();

    private protected abstract void Start();

    private void Dispatch(bool inline = false)
    {
        try
        {
            if (Activation.All(slot => slot.HasValue))
            {
                if (inline)
                {
                    StartInline();
                }
                else
                {
                    Start();
                }
            }
            else
            {
                throw new InvalidOperationException("Invocation activation invariant violated.");
            }
        }
        catch (Exception error)
        {
            Context.AbortPending();
            _completion.TryFail(error);
        }
    }
}

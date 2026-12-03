using Lumyte.Execution;

namespace Lumyte.Pipelines.Execution;

internal abstract class CpuNode
{
    private CpuExecutionContext? _context;
    private PipelineStageCompletionToken _completion;

    internal ICpuSlot[] Activation { get; set; } = [];

    private protected CpuExecutionContext Context => _context!;

    private protected PipelineStageCompletionToken Completion => _completion;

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
            completion.TryFail(error);
        }
    }

    internal virtual void Clear()
    {
        _context = null;
        _completion = default;
    }

    private protected abstract void Start();

    private void Dispatch()
    {
        try
        {
            if (Activation.All(slot => slot.HasValue))
            {
                Start();
            }
            else
            {
                throw new InvalidOperationException("Invocation activation invariant violated.");
            }
        }
        catch (Exception error)
        {
            _completion.TryFail(error);
        }
    }
}

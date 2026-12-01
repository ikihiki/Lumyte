using Lumyte.Execution;

namespace Lumyte.Pipelines.Execution;

internal abstract class CpuNode
{
    private CpuExecutionContext? _context;
    private PipelineStageCompletionToken _completion;

    private protected CpuExecutionContext Context => _context!;

    private protected PipelineStageCompletionToken Completion => _completion;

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
            Start();
        }
        catch (Exception error)
        {
            _completion.TryFail(error);
        }
    }
}

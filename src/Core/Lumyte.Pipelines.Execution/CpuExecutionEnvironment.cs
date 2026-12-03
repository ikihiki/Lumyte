using Lumyte.Execution;

namespace Lumyte.Pipelines.Execution;

// Trusted immutable routing policy. A child never overwrites its parent's policy.
internal sealed class CpuExecutionEnvironment(CpuExecutionContext context, CpuExecutionEnvironment? parent = null, WorkContext? workContext = null, int? scopeId = null)
{
    internal CpuExecutionContext Context { get; } = context;

    internal CpuExecutionEnvironment? Parent { get; } = parent;

    internal WorkContext? WorkContext { get; } = workContext;

    internal int? ScopeId { get; } = scopeId;

    internal void Dispatch(CpuNode node, PipelineStageCompletionToken completion)
    {
        if (WorkContext is WorkContext commandContext)
        {
            commandContext.VerifyAccess();
            node.RunInline(Context, completion);
        }
        else
        {
            node.Queue(Context, completion);
        }
    }
}

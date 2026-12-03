namespace Lumyte.Pipelines.Execution;

internal sealed class CpuSingleCommandNode(CompiledPipelinePlan plan, CpuNode[] members, ICpuSlot export) : CpuWorkNode<CpuInlineOutcome>(new CpuSlot<CpuInlineOutcome>(new object(), -1), false)
{
    internal override void Clear()
    {
        plan.Dispose();
        foreach (CpuNode member in members)
        {
            member.Clear();
        }

        base.Clear();
    }

    private protected override CpuInlineOutcome Invoke()
    {
        // Do not register the inner plan with an external token: a cancellation
        // callback must never drain this private plan on another physical thread.
        // Check the actual root workflow token between inline logical stages instead.
        ValueTask work = plan.ExecuteAsync(new InlineExecutor(members), Context);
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

    private protected override void Publish(CpuInlineOutcome value)
    {
        if (value != CpuInlineOutcome.Canceled)
        {
            Completion.TryComplete(value == CpuInlineOutcome.Available);
        }
        else
        {
            Completion.TryCancel();
        }
    }

    private sealed class InlineExecutor(CpuNode[] nodes) : IPipelineStageExecutor<CpuExecutionContext>
    {
        public void Start(LogicalStageKey key, int callSiteId, CpuExecutionContext context, PipelineStageCompletionToken completion)
        {
            if (context.IsStopping)
            {
                completion.TryCancel();
                return;
            }

            nodes[callSiteId].RunInline(context, completion);
        }
    }
}

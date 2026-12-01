using Lumyte.Pipelines;

// "Where" and typed application callbacks live only in this consumer, not in compiled metadata.
internal sealed class ManagedExecutor : IPipelineStageExecutor<SampleContext>
{
    internal PipelineStageCompletionToken Preparation { get; private set; }

    internal PipelineStageCompletionToken Payload { get; private set; }

    internal PipelineStageCompletionToken ExternalCompletion { get; private set; }

    public void Start(LogicalStageKey key, int callSiteId, SampleContext context, PipelineStageCompletionToken completion)
    {
        context.Started.Add(key.Id);
        context.CallSites.Add(callSiteId);
        switch (key.Id)
        {
            case "PrepareResources": Preparation = completion; return;
            case "Payload": Payload = completion; return;
            case "Wait":
                if (context.Submitted)
                {
                    ExternalCompletion = completion;
                    return;
                }

                break;
            case "Submit": context.Submitted = true; break;
            case "Increment": Increment(context); break;
            case "Input": context.Value = context.Input; break;
            case "Choose":
            case "Yes":
            case "No":
            case "Merge":
            case "Record":
            case "Publish": break;
            default: throw new InvalidOperationException($"Unknown logical stage: {key.Id}");
        }

        if (!completion.TryComplete(context.Selected))
        {
            throw new InvalidOperationException("The stage already ended.");
        }
    }

    internal async Task NotifyExternalEndAsync(Task actualEnd)
    {
        await actualEnd.ConfigureAwait(false);
        if (!ExternalCompletion.TryComplete())
        {
            throw new InvalidOperationException("External completion was already reported.");
        }
    }

    private static void Increment(SampleContext context) => context.Value++;
}

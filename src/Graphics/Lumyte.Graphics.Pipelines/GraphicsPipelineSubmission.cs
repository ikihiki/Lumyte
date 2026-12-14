namespace Lumyte.Graphics.Pipelines;

/// <summary>Tracks an owned pipeline execution accepted by the device queue.</summary>
public readonly struct GraphicsPipelineSubmission
{
    private readonly Task? _completion;

    internal GraphicsPipelineSubmission(Task completion)
    {
        _completion = completion;
    }

    /// <summary>Gets the task that observes GPU completion, state publication, cleanup and any execution errors.</summary>
    public Task Completion => _completion ?? throw new InvalidOperationException("The submission has not been initialized.");
}

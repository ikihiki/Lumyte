namespace Lumyte.Graphics.Pipelines;

/// <summary>Observes one call to <see cref="GraphicsPipelineSession.SubmitAsync{TInput}"/> through the queue boundary.</summary>
/// <remarks>Inspect the outcome after awaiting the call, including when it throws. Each attempt is single use.</remarks>
public sealed class GraphicsSubmissionAttempt
{
    private int _started;

    /// <summary>Gets the last queue boundary reached by this call.</summary>
    public GraphicsSubmissionState State { get; private set; }

    /// <summary>Gets the accepted execution, including when a subsequent consumer fails to return it.</summary>
    public GraphicsPipelineSubmission? Submission { get; private set; }

    internal TaskCompletionSource Submitted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal void Begin()
    {
        if (Interlocked.Exchange(ref _started, 1) != 0)
        {
            throw new InvalidOperationException("A submission attempt can only be used once.");
        }
    }

    internal void EnterQueue() => State = GraphicsSubmissionState.Unknown;

    internal GraphicsPipelineSubmission Accept(Task completion)
    {
        var receipt = new GraphicsPipelineSubmission(completion);
        Submission = receipt;
        State = GraphicsSubmissionState.Accepted;
        return receipt;
    }
}

using Lumyte.Graphics.Abstractions;

namespace Lumyte.UI.Application;

/// <summary>Tracks one direct queue boundary without depending on a graph execution session.</summary>
internal sealed class UiSubmissionAttempt
{
    internal UiSubmissionState State { get; private set; }

    internal Task? Completion { get; private set; }

    internal IGraphicsSubmission Submit(IGraphicsQueue queue, QueueSubmitDesc description)
    {
        if (State != UiSubmissionState.NotSubmitted)
        {
            throw new InvalidOperationException("A submission attempt can only enter the queue once.");
        }

        State = UiSubmissionState.Unknown;
        IGraphicsSubmission receipt = queue.Submit(description);
        State = UiSubmissionState.Accepted;
        Completion = WaitAsync(receipt);
        return receipt;
    }

    internal void TrackCompletion(Task completion)
    {
        if (State != UiSubmissionState.Accepted)
        {
            throw new InvalidOperationException("Only an accepted submission can extend its completion lifetime.");
        }

        Completion = completion;
    }

    private static async Task WaitAsync(IGraphicsSubmission receipt) => await receipt.WaitAsync();
}

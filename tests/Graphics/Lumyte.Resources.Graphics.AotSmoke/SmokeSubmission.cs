using Lumyte.Graphics.Abstractions;

namespace Lumyte.Resources.Graphics.AotSmoke;

internal sealed class SmokeSubmission(SmokeCommands[] commands) : IGraphicsSubmission
{
    public SubmissionStatus Status { get; private set; } = SubmissionStatus.Pending;

    public ValueTask WaitAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        foreach (SmokeCommands command in commands)
        {
            command.Complete();
        }

        Status = SubmissionStatus.Completed;
        return ValueTask.CompletedTask;
    }

    public void Dispose()
    {
        if (Status != SubmissionStatus.Completed)
        {
            throw new InvalidOperationException("Submission must be completed before disposal.");
        }
    }
}

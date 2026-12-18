using Lumyte.Graphics.Abstractions;

namespace Lumyte.Tests.Graphics;

internal sealed class CpuSubmission(Fake3D owner) : CpuResource(owner), IGraphicsSubmission
{
    public SubmissionStatus Status
    {
        get
        {
            if (Disposed)
            {
                return SubmissionStatus.Disposed;
            }

            Check();
            return SubmissionStatus.Completed;
        }
    }

    public ValueTask WaitAsync(CancellationToken cancellationToken = default)
    {
        Check();
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.CompletedTask;
    }
}

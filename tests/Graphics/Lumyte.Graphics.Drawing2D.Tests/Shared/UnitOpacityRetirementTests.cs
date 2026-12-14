using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks folded image programs retain the normal completion-safe frame ownership contract.</summary>
public sealed partial class UnitOpacityRetirementTests
{
    private sealed class Submission : IGraphicsSubmission
    {
        public SubmissionStatus Status { get; set; }

        public ValueTask WaitAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public void Dispose() => Status = SubmissionStatus.Disposed;
    }
}

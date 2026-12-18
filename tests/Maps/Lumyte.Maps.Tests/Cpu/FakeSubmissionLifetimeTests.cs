using Lumyte.Graphics.Abstractions;
using Lumyte.Tests.Graphics;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Preserves the submission status contract used by retryable upload cleanup.</summary>
public sealed class FakeSubmissionLifetimeTests
{
    /// <summary>Disposed status remains observable without permitting waits or leaking managed ownership.</summary>
    [Fact]
    public void DisposedSubmissionRetainsTerminalStatus()
    {
        using var device = new Fake3D();
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        commands.Finish();
        IGraphicsSubmission submission = device.Queue.Submit([commands]);
        Assert.Equal(SubmissionStatus.Completed, submission.Status);
        submission.Dispose();
        Assert.Equal(SubmissionStatus.Disposed, submission.Status);
        Assert.Throws<ObjectDisposedException>(() => submission.WaitAsync());
        submission.Dispose();
    }
}

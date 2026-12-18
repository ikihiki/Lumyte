using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.Graphics.Virtualization.Tests;

/// <summary>Checks bounded foreground pacing independently from native completion.</summary>
public sealed class AdmissionTests
{
    /// <summary>Repeated foreground submissions retain only one future credit.</summary>
    /// <returns>The asynchronous pacing check.</returns>
    [Fact]
    public async Task CreditsDoNotAccumulateUnboundedWorkAsync()
    {
        using var admission = new DrawingFrameAdmission2D();
        admission.OnSubmitted();
        admission.OnSubmitted();
        await admission.WaitAsync();
        Task next = admission.WaitAsync();
        Assert.False(next.IsCompleted);
        await Assert.ThrowsAsync<InvalidOperationException>(() => admission.WaitAsync());
        admission.OnSubmitted();
        await next;
    }

    /// <summary>Cancelled consumers do not prevent future work from receiving a new frame credit.</summary>
    /// <returns>The asynchronous cancellation check.</returns>
    [Fact]
    public async Task CancelledWaitCanBeReplacedAsync()
    {
        using var admission = new DrawingFrameAdmission2D();
        using var cancellation = new CancellationTokenSource();
        Task first = admission.WaitAsync(cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        Task second = admission.WaitAsync();
        admission.OnSubmitted();
        await second;
    }

    /// <summary>Closing admission unblocks pending work without a fictitious successful submission.</summary>
    /// <returns>The asynchronous stop check.</returns>
    [Fact]
    public async Task DisposalUnblocksPendingWorkAsync()
    {
        using var admission = new DrawingFrameAdmission2D();
        Task pending = admission.WaitAsync();
        admission.Dispose();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => admission.WaitAsync());
    }
}

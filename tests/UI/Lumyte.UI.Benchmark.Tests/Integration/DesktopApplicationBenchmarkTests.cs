using Lumyte.UI.Application.Desktop.Benchmark.HostCompletedFrame;
using Xunit;

namespace Lumyte.UI.Benchmark.Tests;

/// <summary>Validates exact completion joins independently of graphics and gates genuine native presentation coverage.</summary>
public sealed partial class DesktopApplicationBenchmarkTests
{
    /// <summary>Proves a concurrent application owner cannot select the native host request's frame.</summary>
    /// <returns>The deterministic thread-identity acknowledgment check.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task ForeignOwnerCannotSelectAcceptedFrameAsync()
    {
        using var listener = new FrameAcknowledgment();
        Task<long> completion = listener.Arm();
        var run = Guid.NewGuid();
        var source = Guid.NewGuid();
        var otherOwner = new Thread(() => listener.Observe(true, run, 1, source));
        otherOwner.Start();
        otherOwner.Join();
        listener.Observe(false, run, 1, source, presented: true);
        Assert.False(completion.IsCompleted);
        listener.Observe(true, run, 2, source);
        listener.Observe(false, run, 2, source, presented: true);
        Assert.Equal(2, await completion);
    }
}

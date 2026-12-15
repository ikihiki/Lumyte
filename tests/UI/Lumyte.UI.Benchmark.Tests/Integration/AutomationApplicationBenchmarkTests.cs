using Lumyte.UI.Application;
using Lumyte.UI.Application.Benchmark;
using Lumyte.UI.Automation;
using Xunit;

namespace Lumyte.UI.Benchmark.Tests;

/// <summary>Semantic oracles for CPU automation and actual headless-owner workloads.</summary>
public sealed partial class AutomationApplicationBenchmarkTests
{
    /// <summary>Checks real owner initialization, repeated frame barriers, and ordered stop/disposal.</summary>
    /// <param name="diagnostics">Whether bounded local diagnostics participate.</param>
    /// <returns>Joined owner completion.</returns>
    [Trait("Execution", "Integration")]
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HeadlessLifecycleJoinsActualOwnerAsync(bool diagnostics)
    {
        var fixture = new ApplicationFixture(100, diagnostics);
        Assert.Equal(UiApplicationState.Created, fixture.App.State);
        await fixture.StartAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(UiApplicationState.Running, fixture.App.State);
        Assert.Equal(1, fixture.FrameOrdinal);
        int owner = await fixture.App.Dispatcher.InvokeAsync(() => Environment.CurrentManagedThreadId);
        Assert.NotEqual(Environment.CurrentManagedThreadId, owner);
        Assert.False(fixture.Host is IUiAutomationScreenshotHost);
        Lumyte.Mathematics.Colors.SRgba<float> before = await fixture.App.Dispatcher.InvokeAsync(() => fixture.ModelColor);
        await fixture.AdvanceAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.NotEqual(before, await fixture.App.Dispatcher.InvokeAsync(() => fixture.ModelColor));
        Assert.Equal(2, fixture.FrameOrdinal);
        UiAutomationSnapshot snapshot = await new UiAutomationPage(fixture.Host).SnapshotAsync();
        Assert.Equal(201, snapshot.Nodes.Count);
        await fixture.DisposeAsync();
        Assert.Equal(UiApplicationState.Stopped, fixture.App.State);
        Assert.True(fixture.App.Completion.IsCompletedSuccessfully);
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.App.RunAsync());
    }
}

using System.Diagnostics;
using System.Diagnostics.Tracing;
using Lumyte.UI.Application.Headless;
using Xunit;
using static Lumyte.UI.Compose;

namespace Lumyte.UI.Application.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class ProfilingTests
{
    /// <summary>Checks the real host preserves supplied cancellation through a held driver request.</summary>
    /// <returns>The verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task ScreenshotHostReportsCancellationWithoutChangingDriverLifetimeAsync()
    {
        using var listener = new Capture((EventKeywords)16);
        var driver = new CaptureDriver();
        UiApplicationBuilder builder = UiApplication.CreateBuilder();
        builder.UseDriver(() => driver);
        builder.UseWindows(_ => [Lumyte.UI.Application.Compose.Window("main", "Capture", root: _ => Panel(), onOpened: _ => driver.Opened.TrySetResult())]);
        await using UiApplication app = builder.Build();
        Task running = app.RunAsync();
        await driver.Opened.Task;
        using var surface = new UiSurface(Panel());
        var host = (Lumyte.UI.Automation.IUiAutomationScreenshotHost)UiApplicationAutomationHost.Create(app, () => surface);
        using var cancellation = new CancellationTokenSource();
        Task<byte[]> capture = host.CapturePngAsync(cancellation.Token).AsTask();
        await driver.Entered.Task;
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => capture);
        Assert.False(driver.Release.Task.IsCompleted);
        Event terminal = Assert.Single(listener.Events, item => item.Id == 12 && (int)item.Payload[4]! == 9);
        Assert.Equal(1, terminal.Payload[5]);
        Assert.Contains(listener.Events, item => item.Id == 12 && (int)item.Payload[4]! == 2 && Equals(item.Payload[0], terminal.Payload[0]));
        driver.Release.SetResult();
        app.RequestStop();
        await running;
    }

    /// <summary>Checks headless owner turns issue and finish real correlated frames.</summary>
    /// <returns>The verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task HeadlessFramesHaveMatchingControlEventsAsync()
    {
        using var listener = new Capture((EventKeywords)7);
        UiApplicationWindowContext? context = null;
        UiApplicationBuilder builder = UiApplication.CreateBuilder().Configure(new() { FrameInterval = TimeSpan.FromMilliseconds(1) });
        builder.UseHeadless().UseRoot(value =>
        {
            context = value;
            return Panel();
        });
        await using UiApplication app = builder.Build();
        Task running = app.RunAsync();
        try
        {
            for (int attempt = 0; app.State != UiApplicationState.Running && attempt < 500; attempt++)
            {
                await Task.Delay(10);
            }

            Assert.NotNull(context);
            await context.Automation.NextFrameAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally
        {
            await app.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));
            await running.WaitAsync(TimeSpan.FromSeconds(10));
        }

        Event[] accepted = listener.Events.Where(item => item.Id == 4).ToArray();
        Assert.NotEmpty(accepted);
        foreach (Event item in accepted)
        {
            Assert.NotEqual(Guid.Empty, (Guid)item.Payload[0]!);
            Assert.True((long)item.Payload[1]! > 0);
            Assert.Single(listener.Events, end => end.Id == 5 && Equals(end.Payload[0], item.Payload[0]) && Equals(end.Payload[1], item.Payload[1]));
        }

        Assert.DoesNotContain(listener.Events, item => item.Id == 0);
    }

    /// <summary>Checks observed work counters survive a later driver exception.</summary>
    /// <returns>The verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task DriverFailurePreservesPartialCountersAsync()
    {
        using var listener = new Capture((EventKeywords)7);
        var driver = new FailingDriver();
        UiApplicationBuilder builder = UiApplication.CreateBuilder().Configure(new() { FrameInterval = TimeSpan.FromMilliseconds(1) });
        builder.UseDriver(() => driver);
        builder.UseRoot(_ => Panel());
        UiApplication app = builder.Build();
        Task running = app.RunAsync();
        await Assert.ThrowsAnyAsync<Exception>(() => running.WaitAsync(TimeSpan.FromSeconds(10)));
        await Assert.ThrowsAnyAsync<Exception>(() => app.DisposeAsync().AsTask());
        Event failed = Assert.Single(listener.Events, item => item.Id == 2 && (int)item.Payload[4]! == 7 && (int)item.Payload[5]! == 2);
        Event completed = Assert.Single(listener.Events, item => item.Id == 3 && Equals(item.Payload[2], failed.Payload[2]) && (int)item.Payload[5]! == 6);
        Assert.Equal(1L, completed.Payload[6]);
        Assert.Single(listener.Events, item => item.Id == 3 && Equals(item.Payload[2], failed.Payload[2]) && (int)item.Payload[5]! == 7);
        Event advance = Assert.Single(listener.Events, item => item.Id == 2 && (int)item.Payload[4]! == 4 && (int)item.Payload[5]! == 2);
        Assert.Single(listener.Events, item => item.Id == 3 && Equals(item.Payload[2], advance.Payload[2]) && (int)item.Payload[5]! == 1 && (long)item.Payload[6]! == 1);
    }

    /// <summary>Checks stages alone stay uncorrelated and reconnect reuses a host run without reusing frame IDs.</summary>
    /// <returns>The verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task HostReconnectPreservesRunAndRestoresCallerActivityAsync()
    {
        using var listener = new Capture((EventKeywords)2);
        using Activity caller = new Activity("caller").Start();
        var driver = new ObservingDriver();
        UiApplicationBuilder builder = UiApplication.CreateBuilder().Configure(new() { FrameInterval = TimeSpan.FromMilliseconds(1) });
        builder.UseDriver(() => driver).UseRoot(_ => Panel());
        await using UiApplication app = builder.Build();
        Task running = app.RunAsync();
        Assert.Same(caller, Activity.Current);
        try
        {
            await WaitForAsync(() => !driver.Keys.IsEmpty);
            Assert.All(driver.Keys, key => Assert.Equal(default, key));
            listener.SetKeywords((EventKeywords)7);
            await WaitForAsync(() => driver.Keys.Any(key => key.Frame > 0));
            UiApplicationProfiling.Key first = driver.Keys.First(key => key.Frame > 0);
            listener.SetKeywords((EventKeywords)2);
            int before = driver.Keys.Count;
            await WaitForAsync(() => driver.Keys.Skip(before).Any(key => key.Frame == 0));
            long previous = driver.Keys.Max(key => key.Frame);
            listener.SetKeywords((EventKeywords)7);
            await WaitForAsync(() => driver.Keys.Any(key => key.Frame > previous));
            UiApplicationProfiling.Key next = driver.Keys.First(key => key.Frame > previous);
            Assert.Equal(first.Run, next.Run);
            Assert.NotEqual(Guid.Empty, next.Run);
            Assert.True(next.Frame > first.Frame);
            Event metadata = Assert.Single(listener.Events, item => item.Id == 11);
            Assert.Equal(first.Run, metadata.Payload[0]);
            Assert.All(metadata.Payload.Skip(1).Take(5), value => Assert.IsType<string>(value));
            Assert.All(metadata.Payload.Skip(6), value => Assert.Equal("unknown", value));
            await WaitForAsync(() => listener.Events.Count(item => item.Id == 11) >= 2);
            Assert.All(listener.Events.Where(item => item.Id == 11), item => Assert.Equal(first.Run, item.Payload[0]));
        }
        finally
        {
            await app.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));
            await running.WaitAsync(TimeSpan.FromSeconds(10));
        }

        Assert.Same(caller, Activity.Current);
        Assert.True(driver.ContinuationsMatched);
    }
}

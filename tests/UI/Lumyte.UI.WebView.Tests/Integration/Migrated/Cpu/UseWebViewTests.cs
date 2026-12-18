using System.Reflection;
using Lumyte.Signals;
using Lumyte.UI.Application;
using Lumyte.UI.Application.WebView.Cef;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.UI.WebView.Tests;

/// <summary>Generated function hooks and the real per-window integration, without loading native CEF.</summary>
public sealed partial class UseWebViewTests
{
    /// <summary>Automatic window context survives bare and graphics root rebuilds, including root-function signals.</summary>
    /// <param name="nested">Whether the hook is nested beneath another function and native layout.</param>
    /// <returns>The verification.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RealWindowProviderSurvivesRebuildAndMissingHelperAsync(bool nested)
    {
        var probe = new WebViewFunctionUi.Probe();
        UiApplicationWindowContext? window = null;
        Widget Root() => nested ? WebViewFunctionUi.Root(probe) : WebViewFunctionUi.HelpPane(probe);
        UiApplicationBuilder builder = Builder();
        builder.UseRoot(context =>
        {
            window = context;
            return Root();
        });
        await using UiApplication app = builder.Build();
        Task running = app.RunAsync();
        await WaitAsync(app, () => app.State == UiApplicationState.Running && probe.Sessions.Count > 0 && probe.Sessions[0].State == UiWebViewState.Faulted);
        await app.Dispatcher.InvokeAsync(() =>
        {
            UiWebViewSession browser = probe.Sessions[0];
            Assert.Equal("cef-helper-unavailable", browser.FailureCode);
            Assert.False(browser.NavigationCommandsAvailable);
            Delegate[] subscribers = Subscribers(browser);
            UiSurface surface = window!.View.CurrentSurface!;
            object token = probe.Tokens[0];

            // Invoke the actual static-content graphics rebuild boundary (no device-loss claim).
            Type contentType = typeof(UiApplication).Assembly.GetType("Lumyte.UI.Application.UiRootApplicationContent")!;
            object graphicsContent = Activator.CreateInstance(contentType, (Func<UiApplicationWindowContext, Widget>)(_ => Root()))!;
            var graphicsRebuild = (ValueTask)contentType.GetMethod("RebuildGraphicsAsync")!.Invoke(graphicsContent, [window])!;
            Assert.True(graphicsRebuild.IsCompletedSuccessfully);
            surface.UpdateLayout();
            for (int index = 0; index < 3; index++)
            {
                surface.Rebuild(Root());
                surface.UpdateLayout();
                probe.Revision.Value++;
                surface.UpdateLayout();
            }

            Assert.All(probe.Sessions, item => Assert.Same(browser, item));
            Assert.All(probe.Tokens, item => Assert.Same(token, item));
            Assert.Equal(subscribers, Subscribers(browser));
            Assert.Null(typeof(UiWebViewSession).GetField("StateChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(browser));
            Assert.Same(browser, window.GetWebViewSession("help", probe.InitialUri));
            Assert.Throws<ArgumentException>(() => window.GetWebViewSession("help", new("https://example.invalid/changed")));
            Assert.Equal("cef-session-budget-exceeded", Assert.Throws<InvalidOperationException>(() => window.GetWebViewSession("second", probe.InitialUri)).Message);
            probe.Click!();
            surface.UpdateLayout();
            Assert.Same(browser, probe.Sessions[^1]);
            Assert.Equal(1, probe.Clicks);
        });
        await app.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));
        await running.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(UiWebViewState.Closed, probe.Sessions[0].State);
        Assert.Empty(Subscribers(probe.Sessions[0]));
    }

    /// <summary>The same logical window key gets a new GUID and session after closure; captured providers cannot escape ownership.</summary>
    /// <returns>The verification.</returns>
    [Fact]
    public async Task ReopenedWindowDoesNotReuseSessionOrCapturedProviderAsync()
    {
        var open = Signal.Create(true);
        var probe = new WebViewFunctionUi.Probe();
        UiApplicationWindowContext? child = null;
        Widget? captured = null;
        int opened = 0;
        int closed = 0;
        UiApplicationBuilder builder = Builder();
        builder.UseWindows(_ => [
            Lumyte.UI.Application.Compose.Window("main", "Main", root: _ => Lumyte.UI.CoreCompose.Panel()),
            Lumyte.UI.Application.Compose.Window(
                "child",
                "Child",
                root: context =>
            {
                child = context;
                captured = context.Services.GetRequiredService<CefWebViewParticipant>().ProvideRootContext(context, WebViewFunctionUi.HelpPane(new WebViewFunctionUi.Probe { ShowView = false }));
                return WebViewFunctionUi.Root(probe);
            },
                isOpen: open,
                onOpened: _ => opened++,
                onClosed: _ => closed++)]);
        await using UiApplication app = builder.Build();
        Task running = app.RunAsync();
        await WaitAsync(app, () => opened == 1);
        Guid firstId = child!.Id;
        UiWebViewSession first = probe.Sessions[0];
        Widget stale = captured!;
        await Task.Run(() => Assert.Throws<InvalidOperationException>(() => new UiSurface(stale)));
        open.Value = false;
        await WaitAsync(app, () => closed == 1);
        await app.Dispatcher.InvokeAsync(() => Assert.Throws<ObjectDisposedException>(() => new UiSurface(stale)));
        open.Value = true;
        await WaitAsync(app, () => opened == 2);
        await app.Dispatcher.InvokeAsync(() =>
        {
            Assert.NotEqual(firstId, child.Id);
            Assert.NotSame(first, probe.Sessions[^1]);
            Assert.Equal(UiWebViewState.Closed, first.State);
            Assert.Throws<ObjectDisposedException>(() => new UiSurface(stale));
        });
        await app.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));
        await running.WaitAsync(TimeSpan.FromSeconds(10));
    }

    /// <summary>Separate applications never reuse the same keyed session through a process-global provider.</summary>
    /// <returns>The verification.</returns>
    [Fact]
    public async Task SeparateApplicationsNeverShareSessionsAsync()
    {
        UiWebViewSession? previous = null;
        Guid previousWindow = default;
        for (int index = 0; index < 2; index++)
        {
            var probe = new WebViewFunctionUi.Probe();
            UiApplicationWindowContext? window = null;
            UiApplicationBuilder builder = Builder().UseRoot(context =>
            {
                window = context;
                return WebViewFunctionUi.Root(probe);
            });
            await using UiApplication app = builder.Build();
            Task running = app.RunAsync();
            await WaitAsync(app, () => app.State == UiApplicationState.Running && probe.Sessions.Count > 0);
            await app.Dispatcher.InvokeAsync(() =>
            {
                Assert.NotEqual(previousWindow, window!.Id);
                Assert.NotSame(previous, probe.Sessions[0]);
                previousWindow = window.Id;
                previous = probe.Sessions[0];
            });
            await app.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));
            await running.WaitAsync(TimeSpan.FromSeconds(10));
        }
    }
}

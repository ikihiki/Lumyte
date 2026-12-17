using Lumyte.Core.Time;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.Windowing;
using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks actual compositor image leases and retiring budget accounting at GPU boundaries.</summary>
public sealed partial class VisualResourceTests
{
    /// <summary>Checks an in-flight composite cannot acknowledge a later final ordinary frame.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task CompletingAnOlderCompositeDoesNotOpenThePageGateAsync()
    {
        UiApplicationWindowContext? context = null;
        UiApplicationBuilder builder = UiApplication.CreateBuilder().UseHeadless().UseRoot(value =>
        {
            context = value;
            return Panel();
        });
        await using UiApplication application = builder.Build();
        Task running = application.RunAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (application.State != UiApplicationState.Running)
        {
            await Task.Delay(1, timeout.Token);
        }

        IUiWindowPresentation presentation = await application.Dispatcher.InvokeAsync(
            () =>
            {
                UiSurface surface = context!.View.CurrentSurface!;
                UiVisualCoordinator coordinator = Assert.IsType<UiVisualCoordinator>(surface.VisualHost);
                Assert.True(application.Windows.TryGetSnapshot(context.Window, out UiWindowSnapshot? window));
                var source = new UiHostedDrawingSource(() => new(1, null, window!.ClientSize, window.Scale, true, true, false, window.KeyboardScopeId));
                var view = new UiWindowPresentationView(window!.Id, window.SourceId, window.Role, window.BoundsInPresentation, window.ClipInPresentation, window.Scale, 1, true);
                ValueTask<IUiWindowPresentation> prepared = source.PreparePresentationAsync(view, surface, default);
                Assert.True(prepared.IsCompletedSuccessfully);
                IUiWindowPresentation token = prepared.Result;
                var flight = new UiPageVisualFlight(application, coordinator, null, null, static () => false);
                coordinator.Page = flight;
                surface.SetPageTransitioning(true);
                flight.Commit();
                var canvas = new Canvas2D();
                canvas.Begin();
                source.Record(canvas);
                _ = canvas.End();
                flight.Advance(false, window);
                Assert.True(flight.IsFinal);
                source.CompleteFrame(true);
                Assert.False(flight.Completion.IsCompleted);
                Assert.True(surface.PageTransitioning);
                canvas.Begin();
                source.Record(canvas);
                _ = canvas.End();
                source.CompleteFrame(true);
                Assert.True(flight.Completion.IsCompletedSuccessfully);
                Assert.False(surface.PageTransitioning);
                return token;
            },
            timeout.Token);
        await presentation.DisposeAsync();
        await application.StopAsync();
        await running.WaitAsync(timeout.Token);
    }

    /// <summary>Checks reversing a retained movement layer prepares opacity storage without dropping its content.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task SlideToFadeReversalUpgradesTheRetainedLayerAsync()
    {
        var driver = new BufferDriver();
        UiApplicationWindowContext? context = null;
        await using UiApplication app = UiApplication.CreateBuilder().UseDriver(() => driver).UseRoot(value =>
        {
            context = value;
            return Panel();
        }).Build();
        Task running = app.RunAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (app.State != UiApplicationState.Running)
        {
            Assert.Null(app.Failure);
            await Task.Delay(1, timeout.Token);
        }

        await app.Dispatcher.InvokeAsync(() =>
        {
            var visible = Signal.Create(true);
            var clock = new ManualClock();
            var effects = new UiElementTransitions { Enter = SlideIn(new(30, 0), Duration.FromSeconds(1)), Exit = FadeOut(Duration.FromSeconds(1)) };
            using var surface = new UiSurface(Rectangle(fill: new SRgba<float>(1, 0, 0, 1), isPresent: visible, transitions: effects));
            surface.VisualHost = new MotionHost();
            surface.SetAnimationClock(clock);
            surface.SetViewport(new(10, 10));
            surface.UpdateLayout();
            UiPresenceEntry entry = Assert.Single(surface.VisualEntries);
            var coordinator = new UiVisualCoordinator(app, surface, () => context!.Window);
            using var layer = new UiVisualLayer(app, coordinator, () => surface.RootElement, entry.NeedsOpacityLayer);
            Assert.True(layer.Ready);
            entry.Begin(clock.Now);
            clock.Advance(Duration.FromSeconds(0.25));
            surface.AdvanceAnimations();
            visible.Value = false;
            surface.UpdateLayout();
            Assert.True(entry.NeedsOpacityLayer);
            layer.RequireOpacityBuffer(entry.NeedsOpacityLayer);
            layer.Advance();
            Assert.Equal(1, driver.Captures);
            Assert.False(layer.Ready);
            entry.Begin(clock.Now);
            clock.Advance(Duration.FromSeconds(0.25));
            surface.AdvanceAnimations();
            Assert.InRange(entry.Pose.Opacity, 0.01f, 0.99f);
            var preparing = new Canvas2D();
            preparing.Begin();
            layer.Draw(preparing, new(0, 0, 10, 10), entry.Pose);
            Assert.Single(preparing.End().Commands);
            driver.CompleteCapture();
            layer.Advance();
            Assert.True(layer.Ready);
            Assert.NotNull(layer.Image);
            var ready = new Canvas2D();
            ready.Begin();
            layer.Draw(ready, new(0, 0, 10, 10), entry.Pose);
            Assert.Single(ready.End().Commands);
        });
        await app.StopAsync();
        await running;
    }

    /// <summary>Checks C1 content reaches the real presence, page and shared capture path.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task C1SubtreesSupportPresencePageAndSharedCaptureAsync()
    {
        var driver = new BufferDriver();
        UiApplicationWindowContext? context = null;
        await using UiApplication app = UiApplication.CreateBuilder().UseDriver(() => driver).UseRoot(value =>
        {
            context = value;
            return Panel();
        }).Build();
        Task running = app.RunAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            while (app.State != UiApplicationState.Running)
            {
                Assert.Null(app.Failure);
                await Task.Delay(1, timeout.Token);
            }

            await app.Dispatcher.InvokeAsync(
            () =>
            {
                using var surface = new UiSurface(Panel()[SizedBox(width: 8, height: 8, sharedElementKey: new UiSharedElementKey("c1"), transitions: new UiElementTransitions { Enter = FadeIn(Duration.FromSeconds(1)) }, with: [Padding.All(1)])[Separator(color: new SRgba<float>(1, 0, 0, 1), with: [Border.Stroke(new(0, 1, 0, 1), 1)])]]);
                surface.VisualHost = new MotionHost();
                surface.SetViewport(new(10, 10));
                surface.UpdateLayout();
                UiElement box = surface.RootElement.Children[0];
                Assert.NotNull(box.Presence);
                Assert.All(surface.RootElement.EnumerateSubtree(), node => Assert.True(node.TransitionCaptureSupported));
                var coordinator = new UiVisualCoordinator(app, surface, () => context!.Window);
                Task<UiVisualSnapshot?> presence = coordinator.CaptureAsync(box, logical: true);
                Task<UiVisualSnapshot?> page = coordinator.CaptureAsync(surface.RootElement, logical: true);
                Task<UiVisualSnapshot?> shared = coordinator.CaptureAsync(surface.FindSharedElement(new("c1"))!, logical: true);
                Assert.Equal(3, driver.Captures);
                Assert.False(presence.IsCompleted);
                driver.CompleteCapture();
                driver.CompleteCapture();
                driver.CompleteCapture();
                Assert.NotNull(presence.GetAwaiter().GetResult());
                Assert.NotNull(page.GetAwaiter().GetResult());
                Assert.NotNull(shared.GetAwaiter().GetResult());
                presence.Result!.Dispose();
                page.Result!.Dispose();
                shared.Result!.Dispose();
            },
            timeout.Token);
        }
        finally
        {
            await app.StopAsync();
            await running.WaitAsync(timeout.Token);
        }
    }
}

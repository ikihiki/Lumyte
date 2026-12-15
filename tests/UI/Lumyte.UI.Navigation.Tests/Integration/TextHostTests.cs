using Lumyte.UI.Application;
using Lumyte.UI.Application.Navigation;
using Xunit;

namespace Lumyte.UI.Navigation.Tests;

/// <summary>Checks navigation quiesces the shared text backend before publishing.</summary>
public sealed partial class TextHostTests
{
    /// <summary>Checks page publication waits for an old text session and starts the new editor only after explicit focus.</summary>
    /// <returns>The verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task NavigationDrainsThePreviousEditorBeforePublishingAsync()
    {
        var backend = new Backend();
        var provider = new LayoutProvider();
        var pages = new EditorPages(provider);
        var content = new UiNavigationApplicationContent(pages, navigation => navigation.RequestNavigate("/first"));
        UiApplicationBuilder builder = UiApplication.CreateBuilder().Configure(new() { FrameInterval = TimeSpan.FromMilliseconds(1) });
        builder.UseDriver(() => new Driver(backend));
        builder.UseTextInput(_ => provider);
        builder.UseContent(_ => content);
        UiApplication app = builder.Build();
        Task running = app.RunAsync();
        await WaitAsync(app, () => app.State == UiApplicationState.Running && content.Navigation.CaptureSnapshot().Phase == UiNavigationPhase.Idle);
        await app.Dispatcher.InvokeAsync(() => Assert.True(content.WindowContext.View.CurrentSurface!.TryFocus(content.WindowContext.View.CurrentSurface.RootElement)));
        await WaitAsync(app, () => backend.Begins == 1);
        Session previous = await app.Dispatcher.InvokeAsync(() => backend.Current!);
        await app.Dispatcher.InvokeAsync(() => previous.DelayRelease = true);
        UiNavigationRequest request = await app.Dispatcher.InvokeAsync(() => content.Navigation.RequestNavigate("/second"));
        await WaitAsync(app, () => content.Navigation.CaptureSnapshot().Phase == UiNavigationPhase.Quiescing);
        await app.Dispatcher.InvokeAsync(() =>
        {
            Assert.False(request.Completion.IsCompleted);
            Assert.Equal("/first", content.WindowContext.View.CaptureNavigationSnapshot().Current!.Route);
            Assert.Equal(1, backend.Begins);
            previous.DelayRelease = false;
        });
        Assert.Equal(UiNavigationStatus.Committed, (await request.Completion.WaitAsync(TimeSpan.FromSeconds(5))).Status);
        await WaitAsync(app, () => content.Navigation.CaptureSnapshot().Phase == UiNavigationPhase.Idle);
        Assert.True(previous.IsReleased);
        Assert.Equal(1, backend.Begins);
        await app.Dispatcher.InvokeAsync(() => Assert.True(content.WindowContext.View.CurrentSurface!.TryFocus(content.WindowContext.View.CurrentSurface.RootElement)));
        await WaitAsync(app, () => backend.Begins == 2);
        await app.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
        await running;
        Assert.Equal(0, backend.Gates);
        Assert.True(backend.Current!.IsReleased);
        await app.DisposeAsync();
    }
}

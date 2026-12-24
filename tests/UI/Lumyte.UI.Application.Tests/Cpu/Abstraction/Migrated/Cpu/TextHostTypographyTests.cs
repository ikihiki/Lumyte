using Lumyte.Graphics.Text;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.Media;
using Lumyte.UI.Styling;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.UI.Application.Tests;

/// <summary>Exercises host-owned text services and resource-free theme typography.</summary>
public sealed partial class TextHostTests
{
    /// <summary>Scoped text services are resolved lazily, receive the theme and retire exactly once.</summary>
    /// <returns>The verification.</returns>
    [Fact]
    public async Task HostSuppliesScopedTextServiceAndThemeAsync()
    {
        int created = 0;
        int disposed = 0;
        HostTypographyService? service = null;
        UiTheme theme = StandardThemes.Light with { Typography = new() { Body = new() { FontSize = 23, FontWeight = 550 } } };
        UiApplicationBuilder builder = UiApplication.CreateBuilder().UseHeadless().Configure(new() { Theme = theme });
        builder.Services.AddScoped<ITextLayoutProvider>(_ =>
        {
            created++;
            service = new(() => disposed++);
            return service;
        });
        builder.UseRoot(_ => Lumyte.UI.Media.Compose.Text(value: "Host text"));
        await using UiApplication app = builder.Build();
        Assert.Equal(0, created);
        Task running = app.RunAsync();
        try
        {
            await WaitAsync(app, () => service?.LastStyle is not null);
            await app.Dispatcher.InvokeAsync(() =>
            {
                Assert.Equal(1, created);
                Assert.Equal(23, service!.LastStyle!.FontSize);
                Assert.Equal(550, service.LastStyle.FontWeight);
                Assert.Equal(1.5f, service.LastStyle.LineHeight);
                Assert.False(service.LastStyle.Italic);
                Assert.Equal(0, disposed);
            });
        }
        finally
        {
            await app.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
            await running;
            await app.DisposeAsync();
        }

        Assert.Equal(1, disposed);
    }

    /// <summary>Popup and dialog content inherit DI services and outer styles without per-node providers.</summary>
    /// <param name="dialog">Whether to open a dialog instead of a popup.</param>
    /// <returns>The asynchronous host-loop verification.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PortalSurfacesInheritHostTextServicesAsync(bool dialog)
    {
        var editorService = new LayoutProvider();
        var open = Lumyte.Signals.Signal.Create(false);
        int created = 0;
        int disposed = 0;
        Guid? opened = null;
        HostTypographyService? display = null;
        UiTheme theme = StandardThemes.Dark with { Typography = new() { Body = new() { FontSize = 23, FontWeight = 550 } } };
        UiApplicationBuilder builder = UiApplication.CreateBuilder().UseHeadless().Configure(new() { Theme = theme });
        builder.Services.AddScoped<ITextLayoutProvider>(_ =>
        {
            created++;
            display = new(() => disposed++);
            return display;
        });
        builder.Services.AddScoped<Lumyte.UI.TextEditing.IUiTextLayoutProvider>(_ => editorService);
        builder.UseRoot(_ => Lumyte.UI.Styling.Compose.Style(new() { Text = new() { FontSize = 31 } })[
            Lumyte.UI.CoreCompose.Stack()[
                Lumyte.UI.Controls.Compose.Button(key: "anchor", width: 40, height: 20),
                Lumyte.UI.CoreCompose.Compute<Widget>(() => dialog
                    ? Lumyte.UI.Windowing.Compose.Dialog(key: "portal", isOpen: open.Value, title: "Dialog", onOpened: value => opened = value.DialogId, onClosed: _ => opened = null)[
                        Lumyte.UI.CoreCompose.Stack()[Lumyte.UI.Media.Compose.Text(value: "Portal text"), Lumyte.UI.TextEditing.Compose.TextBox(text: "edit", testId: "editor", isReadOnly: true, width: 80, height: 24)]]
                    : Lumyte.UI.Windowing.Compose.Popup(key: "portal", anchor: "anchor", isOpen: open.Value, onOpened: value => opened = value.PopupId, onClosed: _ => opened = null)[
                        Lumyte.UI.CoreCompose.Stack()[Lumyte.UI.Media.Compose.Text(value: "Portal text"), Lumyte.UI.TextEditing.Compose.TextBox(text: "edit", testId: "editor", isReadOnly: true, width: 80, height: 24)]])]]);
        await using UiApplication app = builder.Build();
        Task running = app.RunAsync();
        try
        {
            await WaitAsync(app, () => app.Windows.CaptureWindows().Any(window => window.IsVisible && window.IsActive && window.State == Lumyte.UI.Windowing.UiWindowState.Open));
            for (int cycle = 0; cycle < 2; cycle++)
            {
                await app.Dispatcher.InvokeAsync(() => open.Value = true);
                await WaitAsync(app, () => opened is not null && display?.LastStyle is not null);
                await app.Dispatcher.InvokeAsync(() =>
                {
                    UiSurface? surface;
                    Assert.True(dialog ? app.TryGetDialogSurface(opened!.Value, out surface) : app.Popups.TryGetSurface(opened!.Value, out surface));
                    Lumyte.UI.TextEditing.TextBoxElement editor = Assert.Single(UiSurface.CollectElements(surface!.RootElement).OfType<Lumyte.UI.TextEditing.TextBoxElement>());
                    Assert.Same(editorService, editor.Font);
                    Assert.Equal(31, display!.LastStyle!.FontSize);
                    Assert.Equal(550, display.LastStyle.FontWeight);
                    Assert.Equal(1, created);
                    Assert.Equal(0, disposed);
                    open.Value = false;
                });
                await WaitAsync(app, () => opened is null);
            }
        }
        finally
        {
            await app.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
            await running;
            await app.DisposeAsync();
        }

        Assert.Equal(1, disposed);
    }

    private sealed class HostTypographyService(Action dispose) : ITextLayoutProvider, IDisposable
    {
        internal TextStyle? LastStyle { get; private set; }

        public TextLayout2D CreateLayout(string value, float maximumWidth, TextStyle? style = null)
        {
            LastStyle = style;
            return TextLayout2D.FromDrawings(value, default, default, 0, []);
        }

        public void Dispose() => dispose();
    }
}

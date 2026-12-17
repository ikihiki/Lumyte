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
                Assert.Equal(1.2f, service.LastStyle.LineHeight);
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

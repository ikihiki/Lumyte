using System.Numerics;
using System.Reflection;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.Application.WebView.Cef;
using Xunit;

namespace Lumyte.UI.WebView.Tests;

/// <summary>Generated function hooks and the real per-window integration, without loading native CEF.</summary>
public sealed partial class UseWebViewTests
{
    private static UiApplicationBuilder Builder()
    {
        UiApplicationBuilder builder = UiApplication.CreateBuilder().UseHeadless().Configure(new() { FrameInterval = TimeSpan.FromMilliseconds(1) });

        // Engine-free real-window fixture; product still rejects a non-desktop driver.
        typeof(UiApplicationBuilder).GetProperty("IntegrationDriverKind", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(builder, "desktop");
        return builder.UseCefWebViews(new());
    }

    private static IEnumerable<UiElement> Elements(UiElement element) => new[] { element }.Concat(element.Children.SelectMany(Elements));

    private static Vector2 Origin(UiElement element) => new Vector2(element.Bounds.X, element.Bounds.Y) + (element.Parent is null ? Vector2.Zero : Origin(element.Parent));

    private static Delegate[] Subscribers(UiWebViewSession session) =>
        ((Delegate?)typeof(UiWebViewSession).GetField("PixelsChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(session))?.GetInvocationList() ?? [];

    private static async Task WaitAsync(UiApplication app, Func<bool> ready)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (app.State == UiApplicationState.Starting)
        {
            if (app.Completion.IsCompleted)
            {
                await app.Completion;
            }

            await Task.Delay(1, timeout.Token);
        }

        while (!await app.Dispatcher.InvokeAsync(ready, timeout.Token))
        {
            Assert.Null(app.Failure);
            await Task.Delay(1, timeout.Token);
        }
    }

    private sealed class Sessions : IUiWebViewSessions
    {
        private readonly Dictionary<string, UiWebViewSession> _sessions = [];

        internal int Created { get; private set; }

        internal List<WebViewCommand> Commands { get; } = [];

        public UiWebViewSession GetSession(string key, Uri initialUri)
        {
            if (_sessions.TryGetValue(key, out UiWebViewSession? session))
            {
                if (session.InitialUri != initialUri)
                {
                    throw new ArgumentException("immutable initial URI", nameof(initialUri));
                }

                return session;
            }

            Created++;
            session = new(initialUri, () => { }, Commands.Add);
            _sessions.Add(key, session);
            return session;
        }
    }
}

# UI：実験的なCEF host

デスクトップアプリの中にWebページを埋め込む例です。ブラウザー上でUIを動かす[標準ホスト](application-browser.md)とは逆の構成です。CEFのネイティブプロセスが必要です。

部品別の使い方：[WebView](components/web-view.md)

実験的な経路です。`--enable-experimental-cef`など、コード内の明示指定と実際のCEF helperが必要です。

## 実行環境と操作

The default sample shows native UI and does not start a browser. The old in-process CefGlue120 adapter is removed. The optional backend is a separately built Rust/CEF156 process.

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/webview-cef.md#workflow
bash tools/setup/build-cef-helper.sh
export LUMYTE_CEF_HELPER="$PWD/artifacts/cef-helper/target/debug/lumyte-cef-helper"
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/webview-cef.md#workflow --enable-experimental-cef
```

Keep the separate `lumyte-cef-supervisor` beside the helper or launcher. The explicit build script stages both; custom integrations may set `CefWebViewOptions.SupervisorExecutablePath` to an absolute supervisor path. Neither the browser backend nor the optional portal launcher requires Python. .NET communicates commands/state/small notices directly through helper pipes, while pixel bytes use fixed shared-memory slots; the CEF-free supervisor only owns process cleanup, while backend-local `Lumyte.Execution` workflows manage asynchronous I/O lifetime.

Use an absolute helper path. If it is missing, crashes, hangs or cannot initialize sandbox, the session faults locally while the surrounding native controls remain available. Build, registration and normal UI startup do not initialize CEF. The backend has one window-owned document, finite startup/navigation deadlines and explicit cancellation. A matching helper negotiates primary-mouse, wheel, physical-key, committed-Unicode and main-frame expression capabilities; full IME, popups and explicit navigation/history commands remain unavailable.

The enabled sample uses generated function components: MixedPage(initialUri) contains a native header, an interactive native counter and a nested BrowserPane(initialUri). The latter calls UseWebView("page", initialUri) and places its borrowed session inside an inset, clipped Panel. No component receives a window or browser-session argument; UseCefWebViews supplies the window context automatically. Clicking the counter rebuilds ordinary UI without recreating the browser. Unmounting a view does not dispose its window-owned session. The complete source is in BrowserSampleUi.cs. The title button uses EvaluateScriptAsync on that borrowed session and handles unavailable-script/errors without replacing native UI. Page-to-host messages remain disabled by default: explicitly configure CefWebViewOptions.AllowedMessageOrigins with the exact trusted HTTP(S) origin, including its nondefault port. The page uses window.lumyte.postMessage(value); a function component can declare onWebMessageReceived on WebView instead of adding an event subscription on every render. No Window/browser argument transfer or arbitrary .NET host object is required.

The explicit build script stages an optional lumyte-cef-helper-isolated launcher beside the helper. Select that path instead only when the Linux session/portal workaround is needed; its dependencies and display must exist. It starts only an owned private bus/portal and does not modify the host user manager or desktop services. Missing setup remains a browser-local failure. See the native HELPER.md for the exact launcher contract.

Sandbox remains enabled by default. To explicitly evaluate trusted local content without it, add `--allow-unsandboxed-cef --browser-uri=http://127.0.0.1:PORT/pattern` together with `--enable-experimental-cef`. The URI is mandatory in unsafe mode; no external sample page is silently opened. This is not network isolation, and a separate process does not protect against malicious pages without the sandbox.

The product helper has passed a trusted unsandboxed loopback HTTP/pixel/resize/clean-exit trial. A trusted loopback page has additionally been captured inside the actual Desktop UI with adjacent native controls and text, software-Vulkan texture upload, parent clipping and product swapchain-image readback. That initial-composition evidence does not establish arbitrary-site compatibility, browser input, hardware performance or sandboxed acceptance. This host has not passed real sandboxed HTTP/paint/resize/close acceptance. The earlier sandbox-OFF temporary diagnostic by itself only qualified its isolated bus/portal environment; it was not a substitute for these product paths. The native helper is explicitly built, excluded from ordinary solution packaging and not a supported arbitrary-site browser.

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using Lumyte.UI;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Desktop;
using Lumyte.UI.Application.WebView.Cef;
using static Lumyte.UI.Compose;

if (args.Contains("--selfcheck", StringComparer.Ordinal))
{
    UiApplicationBuilder check = UiApplication.CreateBuilder(args).UseDesktop();
    check.UseCefWebViews(new());
    check.UseRoot(_ => Button(width: 80, height: 40));
    await using UiApplication configured = check.Build();
    Console.WriteLine("Optional browser configuration selfcheck passed; no display, CEF, helper or GPU initialized.");
    return 0;
}

bool allowUnsandboxed = args.Contains("--allow-unsandboxed-cef", StringComparer.Ordinal);
string? uriArgument = args.FirstOrDefault(value => value.StartsWith("--browser-uri=", StringComparison.Ordinal));
if (allowUnsandboxed && (uriArgument is null || !args.Contains("--enable-experimental-cef", StringComparer.Ordinal)))
{
    Console.Error.WriteLine("Unsafe CEF requires --enable-experimental-cef and explicit --browser-uri=http(s)://... (trusted local content only).");
    return 2;
}

if (!Uri.TryCreate(uriArgument is null ? "https://example.com/" : uriArgument[14..], UriKind.Absolute, out Uri? browserUri)
    || browserUri.Scheme is not ("http" or "https"))
{
    Console.Error.WriteLine("Expected absolute HTTP/S --browser-uri.");
    return 2;
}

if (allowUnsandboxed)
{
    Console.Error.WriteLine("UNSAFE MODE: CEF sandbox disabled by explicit user choice; trusted local pages only. URL validation is not network isolation.");
}

UiApplicationBuilder builder = UiApplication.CreateBuilder(args).UseDesktop();
bool enabled = args.Contains("--enable-experimental-cef", StringComparer.Ordinal);
if (enabled)
{
    builder.UseCefWebViews(new() { HelperExecutablePath = Environment.GetEnvironmentVariable("LUMYTE_CEF_HELPER"), AllowUnsandboxed = allowUnsandboxed });
}

// The application supplies browser context automatically. Function parameters carry no window/session.
builder.UseRoot(_ => enabled
    ? Lumyte.UI.WebView.Cef.Sample.BrowserSampleUi.MixedPage(browserUri)
    : Button(width: 800, height: 80, automationName: "Native UI — optional browser disabled"));
await using UiApplication app = builder.Build();
await app.RunAsync();
return 0;
```

## BrowserSampleUi

<!-- lumyte:declarations -->
```csharp
using Lumyte.UI;
using Lumyte.Composition;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using static Lumyte.UI.Compose;
using static Lumyte.UI.WebView.UiWebViewHooks;
using WebCompose = Lumyte.UI.WebView.Compose;
using Widget = Lumyte.UI.Widget;

namespace Lumyte.UI.WebView.Cef.Sample;

/// <summary>Mixes native UI and an optional browser without passing a window or session.</summary>
public static partial class BrowserSampleUi
{
    /// <summary>Contains retained function definitions; call the generated factories.</summary>
    public static partial class Definitions
    {
        /// <summary>Builds ordinary native controls around a nested browser component.</summary>
        /// <param name="initialUri">The explicit initial document.</param>
        /// <returns>A fresh mixed UI declaration.</returns>
        [Composable(Factory = "BrowserSampleUi")]
        public static Widget MixedPage(Uri initialUri)
        {
            Signal<int> clicks = UseSignal(0);
            int count = clicks.Value;
            Widget header = Rectangle(width: 688, height: 24, fill: new SRgba<float>(0.1f, 0.25f, 0.5f, 1), automationName: "Native header");
            Widget counterBar = Rectangle(width: 32 + ((count % 8) * 12), height: 24, fill: new SRgba<float>(0.1f, 0.7f, 0.25f, 1));
            Widget counter = Button(width: 160, height: 40, testId: "native-counter", automationName: $"Native counter: {count}", onClick: () => clicks.Value++)[counterBar];
            Widget browserPane = BrowserSampleUi.BrowserPane(initialUri, key: "browser-pane");
            return Stack(spacing: 8, with: [Padding.All(12)])[header, counter, browserPane];
        }

        /// <summary>Gets its borrowed browser from the automatically provided window context.</summary>
        /// <param name="initialUri">The immutable address for this session key.</param>
        /// <returns>A clipped inset browser among ordinary UI containers.</returns>
        [Composable(Factory = "BrowserSampleUi")]
        public static Widget BrowserPane(Uri initialUri)
        {
            UiWebViewSession browser = UseWebView("page", initialUri);
            Widget view = WebCompose.WebView(session: browser, width: 640, height: 360, automationName: "Optional browser");
            Widget script = Button(width: 160, height: 32, automationName: "Evaluate document title", onClick: async () =>
            {
                try
                {
                    string json = await browser.EvaluateScriptAsync("document.title");
                    Console.Error.WriteLine($"Browser title JSON: {json}");
                }
                catch (Exception error) when (error is InvalidOperationException or NotSupportedException or UiWebViewScriptException or OperationCanceledException)
                {
                    Console.Error.WriteLine($"Browser script unavailable: {error.GetType().Name}");
                }
            });
            return Stack(spacing: 8)[script, Panel(width: 688, height: 400, clipToBounds: true, with: [Padding.All(12)], automationName: "Browser container")[view]];
        }
    }
}
```

# UI：ブラウザーの入力と描画

独自ループが必要な場合は、ブラウザーから受け取った入力をUIに渡し、描画をキャンバスに反映します。通常のアプリには[標準ホスト](application-browser.md)を使えます。

**[ブラウザーで実行](../../../samples/Lumyte.Documentation.Runner/wwwroot/ui/browser/index.html)**（WebGPU対応）

青かオレンジの領域をクリックします。Tabでフォーカスを移し、Spaceでも操作できます。終了は Stop です。

右クリックメニューを使う場合は[ポップアップ](popup.md)を参照してください。

## 手元での実行と検証

## 実行環境と操作

同じRunnerをIDで起動します。表示されたURLを開いてください。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/browser.md#workflow --port 8000
```

Wasmは全例で共有します。手動publishした場合は `wwwroot` 全体を配信し、`/ui/browser/index.html` を開きます。

BrowserのcanvasとHostedの領域を同じ入力取得列へ接続するサンプルです。青いButtonはNative提示root、橙色のButtonはHostedです。pointerで対象を選び、Tab／Shift-Tab、Space／Enterでも操作できます。クリック数はconsoleへ出力します。

.NET 10 SDK、WebAssembly対応環境、Slang、WebGPU対応Browserを使用します。

```sh
dotnet publish samples/Lumyte.Documentation.Runner -p:LumyteSamplePlatform=Browser -m:1 -c Release -o artifacts/browser/documentation
## bin/Release/net10.0/publish/wwwroot をlocalhostのHTTPサーバーで配信する
```

`/ui/browser/index.html`を開きます。Canvas外で解放した場合はClickせず、外から戻って解放すると一度だけClickします。Browserでは独立したNative子Windowを作らず、WindowSystemのHostedを使用します。

描画はRGBA16Floatへ記録した後、UNORM swapchainへ提示します。DPIはCanvasの行列で一度だけ適用し、Drawing2DのPixelScaleは1です。提示のGPU完了を毎frame待つ検証用サンプルで、frameの並列実行やGPU画像の再利用は行いません。Stopは実行中frameの完了後に入力・GPU・UI・Windowを解放します。

### 自動確認

Chromiumを使うCDP smoke testを同梱しています。追加のNode packageは不要です。

```sh
node tools/docs/browser-tests/cases/ui.mjs
## GPUを使用せず、実DOM入力とCPUの描画記録だけを確認する場合
LUMYTE_UI_INPUT_ONLY=1 node tools/docs/browser-tests/cases/ui.mjs
```

`CHROME`で実行ファイル、`LUMYTE_SCREENSHOT`で画像保存先を指定できます。DOM capture、canvas外Up、Hosted、keyboard、DPI×2、終了を確認します。`?input-only`はテスト用モードです。描画結果は画面へ提示しません。

2026-10-29の環境では、publishと入力・CPU記録の実Browser操作が成功しました。GPU提示は`mapAsync`の`A valid external Instance reference no longer exists`で失敗し、Lumyteを使わない最小JavaScriptでも同じエラーを再現しました。この環境でGPU提示が成功したとは扱いません。Native AOTは未検証です。

### RenderGraphとResourcesの選択

通常URLは直接描画、`?render-graph`は親graph、`?resources`はDIで設定したDrawing2D資源と親graphを使用します。両方のsurfaceを同じCanvasへ記録し、targetを一度だけimportしてUI passを追加します。親graphがSampled状態へexportしたtargetを既存present passで表示します。StopはGPU完了後にframe資源を返し、ReferenceとDI所有者をdeviceより先に非同期破棄します。

```sh
LUMYTE_UI_RENDER_GRAPH=1 node tools/docs/browser-tests/cases/ui.mjs
LUMYTE_UI_RESOURCES=1 node tools/docs/browser-tests/cases/ui.mjs
```

`?input-only`との併用時はGPUとResourcesを初期化せず、従来のCPU記録確認を行います。自動device復旧はサンプルに含めません。

2026-10-29に新しい2モードもpublishして実行しました。`?resources`はBrowserのcooperative実行を使います。両モードのGPU提示は上記と同じmapAsyncエラーで停止し、描画成功とは扱いません。入力・CPU記録のsmoke testは成功しました。

### Locatorによる自動操作

`?automation`でC#のUiAutomationPageから、保存ButtonのClick、成功indicatorのExpect、Enterによる保存、focusのExpectを実行します。スクリプト実行中は通常のDOM入力をsurfaceへ配送せず、入力leaseを使います。完了後は通常のframeと入力へ戻ります。GPUなしの`?input-only&automation`でも同じ操作を検証できます。

```sh
LUMYTE_UI_AUTOMATION=1 LUMYTE_UI_INPUT_ONLY=1 node tools/docs/browser-tests/cases/ui.mjs
LUMYTE_UI_AUTOMATION=1 LUMYTE_AUTOMATION_SCREENSHOT=/tmp/ui-automation.png node tools/docs/browser-tests/cases/ui.mjs
```

GPUモードのPNGはC#のScreenshotAsyncが新しく描画・readbackした対象surfaceの実画素です。JSホストへbase64で渡し、上記変数で保存できます。CDPの画面キャプチャとは別です。サンプルはcold pipeline準備を含め30秒の期限を指定します。

2026-10-29にpublishし、実ChromiumでC#の保存操作・Expect・Enter、その後のDOM capture、領域外Up、Hosted、keyboard、DPI×2、終了が成功しました。GPU提示・PNGはこの環境で既知のmapAsyncエラーにより未検証です。Native AOTは未検証です。

### Diagnostics経由の操作

`?input-only&diagnostics`で、既存HTTP Agentからこのsurfaceを診断サービスへ公開できます。GPUを使う`?diagnostics`では実readbackのScreenshotも公開します。専用モードの間はDOM入力をsurfaceへ転送せず、Operatorが通常UI入力を操作します。Rootの終了時にはJobとhost清掃を待ちます。

bootstrapの`globalThis.lumyteDiagnosticService`へサービスURL、`globalThis.lumyteDiagnosticGameToken`へゲーム用tokenをホストが一時供給します。tokenをqueryや生成artifactへ含めません。サービスにはBrowserのoriginを明示してCORSを設定します。OperatorTokenは別プロセスのOperatorだけが持ちます。

publishと、診断サービス・型付きOperatorのRelease build後に実行します。

```sh
python3 tools/diagnostics/ui-browser-smoke.py
```

2026-10-29に実ChromiumのHTTP Agentと別プロセスOperatorで、対象発見、control、Click、indicatorのExpect、Enter、count、解放と終了が成功しました。この経路はDOM入力そのものの検証とは分けて扱います。Browser publish時のtrim解析も確認し、既存DI登録のPublicConstructors注釈を修正しました。wasm-toolsによるnative最適化とNative AOTは未検証です。GPU提示／PNGは既知のmapAsync環境エラーにより未検証です。

### Hosted Popupの専用モード

?popupsは注入HostedUiWindowManagerと同じcanvasで通常画面・Popup・submenuを合成します。canvas内を右クリックして開き、緑の保存項目、橙色のsubmenuを操作できます。contextmenuはこのcanvasだけで抑止し、別canvas/tab/window.openは使いません。外側クリックの系列は背面Buttonへ渡さず、canvas外のDOM入力はその要素へ通常どおり配送します。

```sh
LUMYTE_UI_INPUT_ONLY=1 LUMYTE_UI_POPUPS=1 node tools/docs/browser-tests/cases/ui.mjs
```

実Browserのcontextmenu、submenu、Click/Enter/Escape、canvas内外のoutside press、DPI、resize、blur、canvas削除・終了を検証します。input-onlyはCPUの合成記録までを確認し、GPU提示／PNGの検証とは区別します。

2026-10-29に上記の実Chromium検証が成功しました。canvas削除は次のPlatform/WindowSystem pumpより先に検知して終了へ進み、描画・native保持tokenを返してから元Windowを解放します。popup専用モードと従来の通常UIモードをそれぞれ検証します。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
await global::Lumyte.UI.Browser.Sample.Program.InitializeDocumentedSampleAsync();
```

## 補助コード 1

<!-- lumyte:declarations -->
```csharp
using Lumyte.UI;
using System.Runtime.InteropServices.JavaScript;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Browser;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Input;
using Lumyte.Mathematics.Colors;
using Lumyte.Platform.Abstractions;
using Lumyte.Platform.Browser;
using Lumyte.UI.Automation;
using Lumyte.UI.SampleSupport;
using Lumyte.UI.Windowing;
using Lumyte.Windowing;
using static Lumyte.UI.Compose;


namespace Lumyte.UI.Browser.Sample;

internal static partial class Program
{
    private static readonly Queue<InputRecord> _pending = [];

    private static readonly TaskCompletionSource _stopped = new();

    private static readonly TaskCompletionSource _initialized = new();
    private static BrowserPlatform? _platform;
    private static WindowSystem? _windows;
    private static InputSystem? _input;
    private static IWindowInputSource? _source;
    private static UiHostInputRouter? _router;
    private static UiHostPresenter? _presenter;
    private static BrowserDevice? _device;
    private static IGraphicsSurface? _graphics;
    private static IGraphicsSwapchain? _swapchain;
    private static IDisposable? _retained;
    private static WindowNode? _root;
    private static WindowNode? _hosted;
    private static UiSurface? _mainUi;
    private static UiPopupExercise? _popupExercise;
    private static UiSurface? _hostedUi;
    private static UiSampleResources? _resources;
    private static bool _graph;
    private static bool _drawing;
    private static bool _ready;
    private static bool _inputOnly;
    private static bool _automation;
    private static bool _diagnosticMode;
    private static BrowserUiDiagnostics? _diagnostics;
    private static int _clicks;
    private static int _frames;
    private static ButtonElement? _mainButton;
    private static ButtonElement? _hostedButton;

    [JSExport]
    internal static async Task RunAutomationAsync()
    {
        try
        {
            await RunAutomationCoreAsync();
        }
        catch (Exception failure)
        {
            Console.Error.WriteLine(failure.ToString());
            throw;
        }
    }

    [JSExport]
    internal static void OpenPopup(bool contextMenu) => _popupExercise?.Open(contextMenu);

    [JSExport]
    internal static void OutsidePopupPress() => _popupExercise?.OutsidePress();

    [JSExport]
    internal static string GetPopupState() => $"{_popupExercise?.Ready},{_popupExercise?.Current?.State},{_popupExercise?.Clicks},{_popupExercise?.Popups.CapturePopups().Count},{_popupExercise?.Popups.CapturePopups().Count(p => p.State == UiPopupState.Open)}";

    [JSExport]
    internal static string GetState() => $"{_clicks},{_frames},{_mainButton?.IsPressed},{_hostedButton?.IsPressed}";

    [JSExport]
    internal static async Task FrameAsync()
    {
        if (_drawing || !_ready || _platform is null)
        {
            return;
        }

        _drawing = true;
        try
        {
            _platform.PumpEvents();
            _windows!.Update();
            _mainUi!.SetViewport(_root!.ClientSize);
            _mainUi.UpdateLayout();
            _hostedUi!.SetViewport(_hosted!.ClientSize);
            _hostedUi.UpdateLayout();
            _diagnostics?.Pump();
            _popupExercise?.Advance();
            _input!.Update();
            while (_pending.TryDequeue(out InputRecord input))
            {
                if (!_automation && !_diagnosticMode)
                {
                    _router!.Dispatch(input);
                }
            }

            if (!UiHostDrawing.Drawable(_root.NativeWindow.State))
            {
                return;
            }

            DrawingCanvas2D canvas = _graph ? new RenderGraphCanvas2D() : new Canvas2D();
            if (canvas is RenderGraphCanvas2D graphCanvas)
            {
                graphCanvas.Begin();
            }
            else
            {
                ((Canvas2D)canvas).Begin();
            }

            if (_popupExercise is not null)
            {
                _popupExercise.Source.Record(canvas);
            }
            else
            {
                UiHostDrawing.Record(canvas, _root, _mainUi);
            }

            foreach (WindowNode node in _popupExercise is null ? _root.GetHostedOrder() : Array.Empty<WindowNode>())
            {
                if (node == _hosted)
                {
                    UiHostDrawing.Record(canvas, node, _hostedUi);
                }
            }

            if (_inputOnly)
            {
                _ = ((Canvas2D)canvas).End();
                _popupExercise?.Source.CompleteFrame();
                _frames++;
                return;
            }

            SwapchainDesc configuration = UiHostPresenter.Configuration(_graphics!, _root.PixelSize.Width, _root.PixelSize.Height);
            if (_swapchain is null)
            {
                _swapchain = _graphics!.CreateSwapchain(configuration);
            }
            else if (_swapchain.Configuration != configuration)
            {
                _swapchain.Reconfigure(configuration);
            }

            if (canvas is RenderGraphCanvas2D graph)
            {
                await _presenter!.DrawGraphAsync(_swapchain, graph.End(), _resources?.Reference);
            }
            else
            {
                await _presenter!.DrawAsync(_swapchain, ((Canvas2D)canvas).End());
            }

            _popupExercise?.Source.CompleteFrame();
            _frames++;
        }
        finally
        {
            _popupExercise?.Source.CompleteFrame(false);
            _drawing = false;
        }
    }

    [JSExport]
    internal static async Task StopAsync()
    {
        if (_drawing)
        {
            throw new InvalidOperationException("Wait for the current frame before stopping.");
        }

        _ready = false;
        if (_diagnostics is not null)
        {
            await _diagnostics.DisposeAsync();
        }

        _router!.Detach(_hostedUi!);
        _router.Detach(_mainUi!);
        _input!.StopSource(_source!);
        if (_popupExercise is not null)
        {
            await _popupExercise.DisposeAsync();
            _popupExercise = null;
        }

        _input.Dispose();
        _source!.Dispose();
        _swapchain?.Dispose();
        _presenter?.Dispose();
        if (_resources is not null)
        {
            await _resources.DisposeAsync();
        }

        _graphics?.Dispose();
        _device?.Dispose();
        _retained!.Dispose();
        _hostedUi!.Dispose();
        _mainUi!.Dispose();
        _windows!.Dispose();
        _platform!.Dispose();
        _platform = null;
        _ready = false;
        _stopped.SetResult();
    }

    private static async Task RunAutomationCoreAsync()
    {
        await _initialized.Task;
        await using var host = new UiSampleAutomationHost(_mainUi!, async token =>
        {
            token.ThrowIfCancellationRequested();
            await FrameAsync();
        });
        if (_inputOnly)
        {
            await UiAutomationExercise.RunAsync(host);
        }
        else
        {
            var screenshot = new UiSampleScreenshotHost(host, token => UiSampleScreenshot.CaptureAsync(_device!, _mainUi!, _root!.Scale, token));
            await UiAutomationExercise.RunAsync(screenshot);
            var page = new UiAutomationPage(screenshot, new() { Timeout = TimeSpan.FromSeconds(30) });
            JSHost.GlobalThis.SetProperty("lumyteAutomationPng", Convert.ToBase64String(await page.ScreenshotAsync()));
        }

        _automation = false;
    }

    private static async Task StartDiagnosticsAsync()
    {
        if (!_diagnosticMode)
        {
            return;
        }

        _mainUi!.SetViewport(_root!.ClientSize);
        _mainUi.UpdateLayout();
        Func<CancellationToken, ValueTask<byte[]>>? capture = _inputOnly ? null : token => UiSampleScreenshot.CaptureAsync(_device!, _mainUi, _root.Scale, token);
        _diagnostics = await BrowserUiDiagnostics.CreateAsync(
            _mainUi,
            JSHost.GlobalThis.GetPropertyAsString("lumyteDiagnosticService")!,
            JSHost.GlobalThis.GetPropertyAsString("lumyteDiagnosticGameToken")!,
            capture);
    }

    internal static async Task InitializeDocumentedSampleAsync()
    {
        using JSObject canvas = JSHost.GlobalThis.GetPropertyAsJSObject("lumyteUiCanvas") ?? throw new InvalidOperationException("The host must supply its canvas.");
        _platform = await BrowserPlatform.CreateAsync(canvas);
        _windows = new(_platform);
        _root = _windows.CreateNativeWindow(new() { ClientSize = new(480, 320), Title = "UI" }, WindowRole.Normal);
        _hosted = _windows.CreateHostedWindow(new() { Parent = _root, Bounds = new(220, 100, 200, 140) });
        _source = (IWindowInputSource)_platform.CreateInputSource();
        _input = new([_source]);
        _router = new(_source, _source);
        bool saved = false;
        _mainUi = new(BuildMain());
        _mainButton = (ButtonElement)_mainUi.RootElement.Children[0].Children[0];
        Definitions.Widget BuildMain() => Panel()[Stack()[Button(testId: "save", automationName: "保存", onClick: Save)[Rectangle(width: 160, height: 80, fill: new SRgba<float>(0.2f, 0.5f, 0.9f, 1))], new UiSavedIndicator { IsVisible = saved }]];
        void Save()
        {
            saved = true;
            _mainUi!.Rebuild(BuildMain());
            Console.WriteLine($"Main clicks: {++_clicks}");
        }

        Lumyte.UI.Controls.Compose.Definitions.Button hostedButton = Button(onClick: () => Console.WriteLine($"Hosted clicks: {++_clicks}"))[Rectangle(width: 180, height: 120, fill: new SRgba<float>(0.7f, 0.3f, 0.1f, 1))];
        _hostedUi = new(Panel()[hostedButton]);
        _hostedButton = (ButtonElement)_hostedUi.RootElement.Children[0];
        _router.Attach(_root, _mainUi);
        _router.Attach(_hosted, _hostedUi);
        _input.Recorded += _pending.Enqueue;
        _root.Show();
        _hosted.Show();
        _platform.PumpEvents();
        _windows.Update();
        _retained = _root.NativeWindow.RetainNativeTarget();
        _diagnosticMode = JSHost.GlobalThis.GetPropertyAsBoolean("lumyteDiagnostics");
        _automation = JSHost.GlobalThis.GetPropertyAsBoolean("lumyteAutomation");
        _inputOnly = JSHost.GlobalThis.GetPropertyAsBoolean("lumyteInputOnly");
        if (JSHost.GlobalThis.GetPropertyAsBoolean("lumytePopups"))
        {
            if (_automation || _diagnosticMode)
            {
                throw new InvalidOperationException("Choose one sample mode.");
            }

            var scope = Guid.NewGuid();
            _popupExercise = new(
                _mainUi,
                _mainButton,
                () =>
            {
                Lumyte.Windowing.Abstractions.WindowState state = _root.NativeWindow.State;
                return new UiWindowSourceSnapshot(1, _source.TryGetInputWindowId(state.Id, out Lumyte.Input.Abstractions.InputWindowId origin) ? origin : null, state.ClientSize, state.Scale, state.IsVisible, state.IsActive, state.Lifetime == Lumyte.Windowing.Abstractions.WindowLifetime.Closed, scope);
            },
                nativeUnavailableCode: "browser-hosted-only");
            _router = new(_source, _source, _popupExercise.Dispatch);
            _router.Attach(_root, _mainUi);
        }

        if (_inputOnly)
        {
            await StartDiagnosticsAsync();
            _ready = true;
            _initialized.SetResult();
            await _stopped.Task;
            return;
        }

        _device = await BrowserDevice.CreateAsync("./lumyte-graphics.js");
        _graph = JSHost.GlobalThis.GetPropertyAsBoolean("lumyteRenderGraph") || JSHost.GlobalThis.GetPropertyAsBoolean("lumyteResources");
        if (JSHost.GlobalThis.GetPropertyAsBoolean("lumyteResources"))
        {
            _resources = await UiSampleResources.CreateAsync(_device);
            Console.WriteLine("UI Resources initialized with cooperative CPU execution.");
        }

        _graphics = _device.CreateSurface(((BrowserWindow)_root.NativeWindow).CanvasContext);
        _presenter = new(_device);
        await StartDiagnosticsAsync();
        _ready = true;
        _initialized.SetResult();
        await _stopped.Task;
    }
}
```

## 補助コード 2

<!-- lumyte:declarations -->
```csharp
using Lumyte.Diagnostics;
using Lumyte.Diagnostics.Transport;
using Lumyte.Diagnostics.Transport.Http;
using Lumyte.Diagnostics.UI.Automation;
using Lumyte.UI.Automation;
using Lumyte.UI.SampleSupport;
using Microsoft.Extensions.DependencyInjection;

namespace Lumyte.UI.Browser.Sample;

// A dedicated diagnostic mode: do not forward physical input while this host owns the surface.
internal sealed class BrowserUiDiagnostics : IAsyncDisposable
{
    private readonly ServiceProvider _services;
    private readonly AsyncServiceScope _scope;
    private readonly UiAutomationDiagnosticsRuntime _runtime;
    private readonly IDiagnosticPump<Point> _pump;
    private readonly DiagnosticAgent<Point> _agent;
    private readonly UiQueuedAutomationHost _host;
    private Task _connection = Task.CompletedTask;
    private long _frame;

    private BrowserUiDiagnostics(UiSurface surface, string address, string gameToken, Func<CancellationToken, ValueTask<byte[]>>? capture)
    {
        var services = new ServiceCollection();
        services.AddLumyteDiagnostics(options => options.Enabled = true);
        services.AddDiagnosticExecutionPoint<Point>("ui.before-automation");
        services.AddUiAutomationDiagnostics<Point>();
        services.AddDiagnosticAgent<Point>();
        services.AddHttpDiagnosticTransport(options =>
        {
            options.BaseAddress = new Uri(address);
            options.GameToken = gameToken;
        });
        _services = services.BuildServiceProvider();
        _scope = _services.CreateAsyncScope();
        IServiceProvider game = _scope.ServiceProvider;
        _runtime = game.GetRequiredService<UiAutomationDiagnosticsRuntime>();
        _pump = game.GetRequiredService<IDiagnosticPump<Point>>();
        _agent = game.GetRequiredService<DiagnosticAgent<Point>>();
        _host = new(surface);
        IUiAutomationHost host = capture is null ? _host : new UiSampleScreenshotHost(_host, capture);
        _runtime.Register("settings", surface, host, new() { AllowInput = true, AllowScreenshots = capture is not null });
        game.GetRequiredService<DiagnosticTelemetry>().Start();
        _pump.Activate();
    }

    public async ValueTask DisposeAsync()
    {
        _runtime.BeginStop();
        while (!_runtime.IsStopped)
        {
            Pump();
            await Task.Delay(1);
        }

        _pump.Deactivate();
        await _agent.DisposeAsync();
        await _connection;
        await _host.DisposeAsync();
        _runtime.Dispose();
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
    }

    internal static async Task<BrowserUiDiagnostics> CreateAsync(UiSurface surface, string address, string gameToken, Func<CancellationToken, ValueTask<byte[]>>? capture = null)
    {
        var diagnostics = new BrowserUiDiagnostics(surface, address, gameToken, capture);
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await diagnostics._agent.ConnectAsync(timeout.Token);
            diagnostics._connection = diagnostics.ObserveConnectionAsync();
            Console.WriteLine("Browser UI diagnostics connected.");
            return diagnostics;
        }
        catch
        {
            await diagnostics.DisposeAsync();
            throw;
        }
    }

    internal void Pump()
    {
        var frame = new DiagnosticFrame(_frame++, 0);
        _pump.Pump(frame, new(TimeSpan.FromMilliseconds(2), 16));
        _runtime.Advance(frame);
        _host.AdvanceFrame();
    }

    private async Task ObserveConnectionAsync()
    {
        try
        {
            await _agent.RunAsync();
        }
        catch (Exception)
        {
            Console.WriteLine("Browser diagnostic connection ended.");
        }
        finally
        {
            _runtime.NotifySessionClosed(_agent.SessionId);
        }
    }

    private sealed class Point;
}
```

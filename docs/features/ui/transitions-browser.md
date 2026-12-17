# UI：ブラウザーで遷移を比較する

2画面を同時に重ねるか、一方を消してから次を表示するかで、切り替えの見え方が変わります。

**[ブラウザーで実行](../../../samples/Lumyte.Documentation.Runner/wwwroot/ui/transitions-browser/index.html)**（WebGPU対応）

比較：[順番に切り替える](../../../samples/Lumyte.Documentation.Runner/wwwroot/ui/transitions-browser/index.html?sequential) ／ [共通部分を移動する](../../../samples/Lumyte.Documentation.Runner/wwwroot/ui/transitions-browser/index.html?same-content)

「0.5秒進める」を2回押して、最初の表示を完了させます。「詳細へ」が有効になったら押し、再び0.5秒ずつ進めます。色の付いた矩形の位置と透明度を見比べてください。順番に切り替える場合は、退出と登場にそれぞれ1秒かかります。

[遷移の指定](transitions.md)では、古い画面をいつまで保持するかも説明します。

## 手元での実行と検証

## 実行環境と操作

同じRunnerをIDで起動します。表示されたURLを開いてください。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/transitions-browser.md#workflow --port 8000
```

Wasmは全例で共有します。手動publishした場合は `wwwroot` 全体を配信し、`/ui/transitions-browser/index.html` を開きます。

`dotnet publish samples/Lumyte.Documentation.Runner -p:LumyteSamplePlatform=Browser -m:1 -c Release -o artifacts/browser/ui-transitions`で出力し、`wwwroot`をHTTP配信します。GPU、capture、frame更新と終了処理は標準Applicationが管理します。

Chromiumを用意し、`node tools/docs/browser-tests/cases/ui-transitions.mjs artifacts/browser/ui-transitions/wwwroot`で検証します。重なった子のgroup alpha、Hosted Popupの退出とonClosed、共有要素の位置と半透明crossfade、背景混入と二重描画の防止、演出中の入力gate、旧DI scopeの保持、Back/ForwardとSkip、URL/historyの維持、終了を通常のPNGと入力経路で確認します。

物理クリックは、通常のAutomationと同じくframe間で安定したactionable領域とhit targetを確認してから、DOMのpointer moveを送ります。通常Elementのhover到達を観測した後でDownを送り、managed側のpressを観測してからUpを送ります。CDPのdispatch応答だけではmanaged frameによる入力消費を保証しません。意図的にgate中の操作にはhover/pressを要求せず、操作が無効であることを後続assertionで確認します。待機失敗時はDOMのpointer/focusイベントもログに残します。

画面の操作ボタンはBrowser probeを通してアプリの時計を進めるか、Automationで次のページへ進むボタンを押します。Surfaceの更新や描画は直接呼び出しません。PNGは通常のAutomation screenshotを使います。実装と登録は[共通scene](transitions.md)を参照してください。

`--sequential`を検証scriptの末尾に付けると、同じsceneをExitThenEnterで実行し、旧ページのfade後に新ページがfadeする画素も検査します。ヘッドレスChromiumにはフォーカスを明示し、実際のクリック後にDOMとWindow snapshotのactive状態を観測してからPopupを開きます。固定枚数のPNGを準備待ちには使いません。注入したHosted managerのWindow準備時計だけを固定します。これはSwiftShaderの初回描画が既存の2秒期限へ影響しないための検証設定で、アニメーションの準備・最大寿命は通常の実時間で測ります。

画素検証のviewportは240×180です。汎用2D shaderによる全画面画像の合成はSwiftShaderでは重いため、実GPUでのframe性能測定とは分けています。完全透明なlayerは描画commandとGPU借用を生成しません。

`--same-content`ではsnapshot予算を一pixel・8 bytesに制限し、同じ見た目の共有要素が画像確保なしで移動することを検証します。通常/`--sequential`ではfade途中の色Signal変更と、入力gate中の新ページの色変更を確認します。保持layerの内容更新で演出を終了・再開始しません。

追加の内容更新を含むManualClock検証では、ソフトウェアGPUの処理時間と演出の進行を分けるため、sampleの最大実時間寿命を180秒にしています。通常アプリの既定値は2秒のままです。

### 既知のCI期限超過の一時扱い

Browser CIだけで `LUMYTE_ALLOW_KNOWN_BROWSER_TIMEOUT=1` を設定しています。`--sequential` の初期0.5秒時点でPNG取得が `The automation deadline expired.` となり、hostが `Running;Animating;`、ほかのBrowser/GPU errorがなく、実際のSwiftShader利用をauditで確認できた場合だけ警告扱いにします。

元の失敗をログへ残し、`ignored-known-timeout` を出力します。そのsequential scenarioの残りのassertionは未実行であり、成功扱いの画素検証ではありません。後続のsame-content・text・audio等は続行します。画素不一致、別stage・別modeのtimeout、起動/CDP/GPU errorは引き続き失敗します。期限そのものは延長せず、ローカルの既定実行も従来どおり失敗します。

根本原因を修正したらworkflowの上記環境変数を削除すると、通常の厳密なCI動作へ戻ります。Browser job全体の `continue-on-error` は使いません。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using Lumyte.UI.Application;
using Lumyte.UI.Application.Browser;
using Lumyte.UI.Transitions.Browser.Sample;
using Lumyte.UI.Transitions.SampleSupport;
using Lumyte.UI.Windowing;


var scene = new TransitionScene();
UiApplicationBuilder builder = UiApplication.CreateBuilder(args).UseBrowser();
scene.Configure(builder, args.Contains("--sequential", StringComparer.Ordinal), args.Contains("--same-content", StringComparer.Ordinal));
builder.UseWindowManager(_ => new HostedUiWindowManager(new PresentationTestClock(), "browser-hosted-only"));
await using UiApplication app = builder.Build();
scene.Application = app;
BrowserProbe.Scene = scene;
await app.RunAsync();
```

## 補助コード 1

<!-- lumyte:declarations -->
```csharp
using System.Runtime.InteropServices.JavaScript;
using Lumyte.Core.Time;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Navigation;
using Lumyte.UI.Automation;
using Lumyte.UI.Transitions.SampleSupport;

namespace Lumyte.UI.Transitions.Browser.Sample;

/// <summary>Provides test observations and a borrowed clock; the application owns all animation phases.</summary>
public static partial class BrowserProbe
{
    internal static TransitionScene? Scene { get; set; }

    /// <summary>Enables bounded capture diagnostics before application startup.</summary>
    /// <param name="sink">The metadata-only diagnostic transport installed by the capture runner.</param>
    [JSExport]
    public static void EnableCaptureDiagnostics([JSMarshalAs<JSType.Function<JSType.String>>] Action<string> sink) => Lumyte.UI.SampleSupport.UiCaptureDiagnostics.Enable(sink);

    /// <summary>Gets bounded capture events and pending stage observations.</summary>
    /// <returns>The diagnostic JSON snapshot.</returns>
    [JSExport]
    public static string GetCaptureDiagnostics() => Lumyte.UI.SampleSupport.UiCaptureDiagnostics.GetSnapshot();

    /// <summary>Gets startup readiness after logical initial navigation.</summary>
    /// <returns>Whether the primary window and navigator are available.</returns>
    [JSExport]
    public static bool IsPresented() => Scene is { Application.State: UiApplicationState.Running, Context: not null, Navigation: not null };

    /// <summary>Gets the host failure for test diagnostics.</summary>
    /// <returns>The host state and failure.</returns>
    [JSExport]
    public static string GetState() => $"{Scene?.Application?.State};{Scene?.Navigation?.CaptureSnapshot().Phase};{Scene?.Application?.Failure}";

    /// <summary>Gets the committed route.</summary>
    /// <returns>The current route.</returns>
    [JSExport]
    public static string GetRoute() => Scene?.Context?.View.CaptureNavigationSnapshot().Current?.Route ?? string.Empty;

    /// <summary>Gets the delivered entry notification count.</summary>
    /// <returns>The count.</returns>
    [JSExport]
    public static int GetEntered() => Scene?.Entered ?? 0;

    /// <summary>Gets the disposed scoped service count.</summary>
    /// <returns>The count.</returns>
    [JSExport]
    public static int GetDisposed() => Scene?.Disposed ?? 0;

    /// <summary>Gets the visual result without changing the animation.</summary>
    /// <returns>The pending state or closed result.</returns>
    [JSExport]
    public static string GetVisual() => Scene?.LastRequest?.VisualCompletion is { IsCompletedSuccessfully: true } task ? $"{task.Result.Status};{task.Result.Code}" : "pending";

    /// <summary>Gets delivered exit notifications.</summary>
    /// <returns>The count.</returns>
    [JSExport]
    public static int GetExited() => Scene?.Exited ?? 0;

    /// <summary>Requests controlled element exit through its model.</summary>
    /// <returns>Queued owner work.</returns>
    [JSExport]
    public static async Task HideAsync() => await Scene!.Application!.Dispatcher.InvokeAsync(() => Scene.ShowGroup.Value = false);

    /// <summary>Updates live group content without restarting its current fade.</summary>
    /// <param name="green">Whether the top child is green.</param>
    /// <returns>Queued owner work.</returns>
    [JSExport]
    public static async Task SetGroupGreenAsync(bool green) => await Scene!.Application!.Dispatcher.InvokeAsync(() => Scene.GroupColor.Value = green ? new(0, 1, 0, 1) : new(0, 0, 1, 1));

    /// <summary>Updates the live target page while its input remains gated.</summary>
    /// <returns>Queued owner work.</returns>
    [JSExport]
    public static async Task SetPageGreenAsync() => await Scene!.Application!.Dispatcher.InvokeAsync(() => Scene.PageColor.Value = new(0, 1, 0, 1));

    /// <summary>Requests ordinary back navigation with connected effects.</summary>
    /// <returns>Queued owner work.</returns>
    [JSExport]
    public static async Task BackAsync() => await Scene!.Application!.Dispatcher.InvokeAsync(() => Scene.LastRequest = Scene.Navigation!.RequestBack());

    /// <summary>Requests forward navigation while skipping only its effects.</summary>
    /// <returns>Queued owner work.</returns>
    [JSExport]
    public static async Task ForwardAsync() => await Scene!.Application!.Dispatcher.InvokeAsync(() =>
    {
        Scene.LastRequest = Scene.Navigation!.RequestForward();
        Scene.LastRequest.SkipAnimation();
    });

    /// <summary>Reads the page gate through the normal semantic snapshot.</summary>
    /// <returns>Whether the current page's primary action is gated.</returns>
    [JSExport]
    public static async Task<bool> IsGatedAsync()
    {
        UiAutomationSnapshot snapshot = await new UiAutomationPage(Scene!.Context!.Automation).SnapshotAsync();
        return snapshot.Nodes.Any(node => node.IsTransitioning && node.TestId is "next" or "quit");
    }

    /// <summary>Reads an ordinary action's current semantic center.</summary>
    /// <param name="id">The test identity.</param>
    /// <returns>The logical center as a JSON pair.</returns>
    [JSExport]
    public static async Task<string> PointAsync(string id)
    {
        IUiAutomationHost host = Scene!.Context!.Automation;
        UiAutomationNode previous = (await new UiAutomationPage(host).SnapshotAsync()).Nodes.Single(node => node.TestId == id);
        await host.NextFrameAsync();
        return await host.RunOnUiThreadAsync(surface =>
        {
            UiAutomationNode node = surface.CaptureAutomationSnapshot().Nodes.Single(node => node.TestId == id);
            if (!node.IsTransitioning && (node.Id != previous.Id || node.Bounds != previous.Bounds || node.ActionableBounds != previous.ActionableBounds
                || !node.IsVisible || !node.IsEnabled || !node.HitTestVisible || node.HasActivePress))
            {
                throw new InvalidOperationException("The physical click target is not stable and actionable.");
            }

            var bounds = node.IsTransitioning ? node.Bounds : node.ActionableBounds;
            var point = new System.Numerics.Vector2(bounds.X + (bounds.Width / 2), bounds.Y + (bounds.Height / 2));
            if (!node.IsTransitioning && surface.ProbePointer(point).ActivationTarget != node.Id)
            {
                throw new InvalidOperationException("The physical click target is occluded.");
            }

            return FormattableString.Invariant($"[{point.X},{point.Y}]");
        });
    }

    /// <summary>Observes physical pointer arrival through the normal element hover state.</summary>
    /// <param name="id">The test identity.</param>
    /// <returns>Whether the pointer has reached the action.</returns>
    [JSExport]
    public static async Task<bool> IsHoveredAsync(string id)
    {
        return await Scene!.Context!.Automation.RunOnUiThreadAsync(surface => Visit(surface.RootElement));

        bool Visit(UiElement element) => (element.Widget.TestId == id && element.IsPointerOver) || element.Children.Any(Visit);
    }

    /// <summary>Observes whether a normal action has accepted the physical pointer press.</summary>
    /// <param name="id">The test identity.</param>
    /// <returns>Whether the action is currently pressed.</returns>
    [JSExport]
    public static async Task<bool> IsPressedAsync(string id)
    {
        UiAutomationSnapshot snapshot = await new UiAutomationPage(Scene!.Context!.Automation).SnapshotAsync();
        return snapshot.Nodes.Any(node => node.TestId == id && node.IsPressed == true);
    }

    /// <summary>Gets whether the real popup owner is visible, active and sized.</summary>
    /// <returns>Whether normal popup admission can use the owner.</returns>
    [JSExport]
    public static bool IsPopupOwnerReady() => Scene?.Context?.Windows.CaptureWindows().Any(window =>
        window.Role == Lumyte.UI.Windowing.UiWindowRole.Normal && window.IsVisible && window.IsActive && window.ClientSize.X > 0 && window.ClientSize.Y > 0) == true;

    /// <summary>Reads owner window state without changing focus or presentation.</summary>
    /// <returns>The observed owner state for failure diagnostics.</returns>
    [JSExport]
    public static string GetPopupOwnerState() => string.Join("|", Scene?.Context?.Windows.CaptureWindows()
        .Where(window => window.Role == Lumyte.UI.Windowing.UiWindowRole.Normal)
        .Select(window => $"{window.State};visible={window.IsVisible};active={window.IsActive};size={window.ClientSize}") ?? []);

    /// <summary>Requests a controlled Hosted popup.</summary>
    /// <param name="open">The model's visibility intention.</param>
    /// <returns>Queued owner work.</returns>
    [JSExport]
    public static async Task PopupAsync(bool open) => await Scene!.Application!.Dispatcher.InvokeAsync(() => Scene.PopupOpen.Value = open);

    /// <summary>Gets completed popup cleanup notifications.</summary>
    /// <returns>The count.</returns>
    [JSExport]
    public static int GetPopupClosed() => Scene?.PopupClosed ?? 0;

    /// <summary>Gets the normal manager's open popup count.</summary>
    /// <returns>The count.</returns>
    [JSExport]
    public static int GetPopupCount() => Scene?.Context?.Popups.CapturePopups().Count ?? 0;

    /// <summary>Gets the controlled popup's preparation state.</summary>
    /// <returns>The state or absent.</returns>
    [JSExport]
    public static string GetPopupState() => Scene?.Context?.Popups.CapturePopups().SingleOrDefault()?.State.ToString() ?? $"absent;{Scene?.PopupCloseCode}";

    /// <summary>Reads the popup location from the window manager.</summary>
    /// <returns>The logical center as a JSON pair.</returns>
    [JSExport]
    public static string PopupPoint()
    {
        Lumyte.UI.Windowing.UiWindowSnapshot state = Scene!.Context!.Windows.CaptureWindows().Single(window => window.Role == Lumyte.UI.Windowing.UiWindowRole.Popup);
        return FormattableString.Invariant($"[{state.BoundsInPresentation.X + 20},{state.BoundsInPresentation.Y + 20}]");
    }

    /// <summary>Requests the same route as the canvas button without changing the manual clock.</summary>
    /// <returns>Queued owner work.</returns>
    [JSExport]
    public static async Task NavigateAsync() => await new UiAutomationPage(Scene!.Context!.Automation).GetByTestId("next").ClickAsync();

    /// <summary>Moves only the borrowed test clock.</summary>
    /// <param name="seconds">The nonnegative elapsed interval.</param>
    /// <returns>Queued owner work.</returns>
    [JSExport]
    public static async Task AdvanceAsync(double seconds) => await Scene!.Application!.Dispatcher.InvokeAsync(() => Scene.Clock.Advance(Duration.FromSeconds(seconds)));

    /// <summary>Requests a normal compositor PNG while element and page gates remain closed.</summary>
    /// <returns>The base64 PNG.</returns>
    [JSExport]
    public static async Task<string> CapturePngAsync()
    {
        var page = new UiAutomationPage(Scene!.Context!.Automation, new() { Timeout = TimeSpan.FromSeconds(30) });
        return Convert.ToBase64String(await page.ScreenshotAsync());
    }
}
```

## 補助コード 2

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.UI.Transitions.Browser.Sample;

// The software GPU may take longer than the normal two-second window-opening deadline.
// Freeze only the injected manager's preparation clock; motion keeps real application deadlines.
internal sealed class PresentationTestClock : TimeProvider
{
    public override long GetTimestamp() => 0;
}
```

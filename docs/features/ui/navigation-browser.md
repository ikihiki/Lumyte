# UI：ブラウザーでページ遷移

同じウィンドウの中で表示するページだけを交換します。

**[ブラウザーで実行](../../../samples/Lumyte.Documentation.Runner/wwwroot/ui/navigation-browser/index.html)**（WebGPU対応）

「青ペン」か「ノート」を選ぶと、詳細のボタンにその商品名が表示されます。商品名の横の「終了」で閉じます。

[ページ定義](navigation.md)の `RequestNavigate` が遷移先を決めます。ブラウザーで別のURLを開く操作とは異なります。

## 手元での実行と検証

## 実行環境と操作

同じRunnerをIDで起動します。表示されたURLを開いてください。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/navigation-browser.md#workflow --port 8000
```

Wasmは全例で共有します。手動publishした場合は `wwwroot` 全体を配信し、`/ui/navigation-browser/index.html` を開きます。

`dotnet publish samples/Lumyte.Documentation.Runner -p:LumyteSamplePlatform=Browser -m:1 -c Release -o artifacts/browser/ui-navigation`で出力し、`wwwroot`をHTTP配信してください。標準hostがBrowserの描画・入力・ページ切替を管理します。

Chromiumを用意し、`node tools/docs/browser-tests/cases/ui-navigation.mjs artifacts/browser/ui-navigation/wwwroot`で検証できます。通常クリックでページを切り替え、GPU PNGの画素、Window IDの維持、Surface IDの交換、URL/historyが変わらないこと、終了を検査します。

標準hostとの接続には任意の`Lumyte.UI.Application.Navigation`を明示参照し、`using Lumyte.UI.Application.Navigation;`を追加します。通常のApplication／driverへNavigation依存を追加しません。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using Lumyte.Graphics.Text.Parley;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Browser;
using Lumyte.UI.Application.Navigation;
using Lumyte.UI.Navigation;
using Lumyte.UI.Navigation.Browser.Sample;
using Lumyte.UI.Navigation.SampleSupport;


UiApplication? application = null;
using var labels = new ParleyTextEngine2D();
var font = UiPreview.CreateLabelFont(labels);
Lumyte.UI.Compose.Definitions.Widget Caption(string label) =>
    Text(value: label, layoutProvider: font, with: [Align.Center()]);
var pages = new ExamplePages(() => application!.RequestStop(), Caption);
UiNavigationApplicationContent? content = null;
content = new(pages, navigation => navigation.RequestNavigate(ExamplePages.Home, default), onCompleted: result =>
{
    if (result.Status == UiNavigationStatus.Committed)
    {
        BrowserProbe.Context = content!.WindowContext;
    }
});
UiApplicationBuilder builder = UiApplication.CreateBuilder(args).UseBrowser().UseContent(_ => content);
await using UiApplication app = application = builder.Build();
BrowserProbe.Application = app;
await app.RunAsync();
```

## 補助コード 1

<!-- lumyte:declarations -->
```csharp
using System.Runtime.InteropServices.JavaScript;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Navigation;
using Lumyte.UI.Automation;

namespace Lumyte.UI.Navigation.Browser.Sample;

/// <summary>Exposes the sample's automation PNG for the browser smoke test.</summary>
public static partial class BrowserProbe
{
    internal static UiApplicationWindowContext? Context { get; set; }

    internal static UiApplication? Application { get; set; }

    /// <summary>Enables bounded capture diagnostics before application startup.</summary>
    /// <param name="sink">The metadata-only diagnostic transport installed by the capture runner.</param>
    [JSExport]
    public static void EnableCaptureDiagnostics([JSMarshalAs<JSType.Function<JSType.String>>] Action<string> sink) => Lumyte.UI.SampleSupport.UiCaptureDiagnostics.Enable(sink);

    /// <summary>Gets bounded capture events and pending stage observations.</summary>
    /// <returns>The diagnostic JSON snapshot.</returns>
    [JSExport]
    public static string GetCaptureDiagnostics() => Lumyte.UI.SampleSupport.UiCaptureDiagnostics.GetSnapshot();

    /// <summary>Gets the owner state used by the browser smoke test.</summary>
    /// <returns>The lifecycle and target state.</returns>
    [JSExport]
    public static string GetState() => $"{Application?.State}; {Application?.Failure}";

    /// <summary>Tests that the first frame has been presented before the screenshot request.</summary>
    /// <returns>Whether the sample root is visible in committed geometry.</returns>
    [JSExport]
    public static bool IsPresented() => Application?.State == UiApplicationState.Running && Context is { } context && context.Windows.TryGetSnapshot(context.Window, out Lumyte.UI.Windowing.UiWindowSnapshot? snapshot) && snapshot is { IsVisible: true };

    /// <summary>Gets the currently published in-app route.</summary>
    /// <returns>The route, or an empty string before commit.</returns>
    [JSExport]
    public static string GetRoute() => Context?.View.CaptureNavigationSnapshot().Current?.Route ?? string.Empty;

    /// <summary>Gets the stable window and changing surface identities.</summary>
    /// <returns>The current publication identities.</returns>
    [JSExport]
    public static string GetIdentities() => Context is { } context ? $"{context.Window};{context.View.CaptureNavigationSnapshot().Current?.SurfaceId}" : string.Empty;

    /// <summary>Captures the actual application frame through its public automation host.</summary>
    /// <returns>The PNG encoded for the test bridge.</returns>
    [JSExport]
    public static async Task<string> CapturePngAsync()
    {
        var page = new UiAutomationPage(Context?.Automation ?? throw new InvalidOperationException("The sample has not opened its root."), new() { Timeout = TimeSpan.FromSeconds(30) });
        return Convert.ToBase64String(await page.ScreenshotAsync());
    }
}
```

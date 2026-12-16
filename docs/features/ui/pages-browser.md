# UI：ブラウザーで画面間の状態を共有する

ページごとに必要なサービスを渡しながら、幅の設定は別の画面にも引き継ぎます。

**[ブラウザーで実行](../../../samples/Lumyte.Documentation.Runner/wwwroot/ui/pages-browser/index.html)**（WebGPU対応）

左上の灰色の領域を押し、詳細ページの青いボタンへ切り替わることを確認します。もう一度押すと終了します。

[ページ登録と依存関係](pages.md)で `MapPage` と共有モデルの範囲を確認できます。

## 手元での実行と検証

## 実行環境と操作

同じRunnerをIDで起動します。表示されたURLを開いてください。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/pages-browser.md#workflow --port 8000
```

Wasmは全例で共有します。手動publishした場合は `wwwroot` 全体を配信し、`/ui/pages-browser/index.html` を開きます。

`dotnet publish samples/Lumyte.Documentation.Runner -p:LumyteSamplePlatform=Browser -m:1 -c Release -o artifacts/browser/ui-pages`で出力し、`wwwroot`をHTTP配信します。Headless sampleと同じ`MapPage`／`MapGroup`のclass・関数ページを使い、Scopeの生成・破棄回数も検査します。

Chromiumを用意し、`node tools/docs/browser-tests/cases/ui-pages.mjs artifacts/browser/ui-pages/wwwroot`で通常クリック、GPU PNGの画素、Window IDの維持、Surface IDの交換、URL/historyの維持、終了を検証します。Browserのprobeと検査scriptはNavigation sampleと共有し、検証用のJS bridgeをアプリpackageへ公開しません。

共有モデルの`Width` SignalをButtonとRectangleの引数へ直接渡します。通常クリックで値を更新してから遷移し、UI側が購読と旧surface解放を管理します。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using Lumyte.UI.Application;
using Lumyte.UI.Application.Browser;
using Lumyte.UI.Navigation.Browser.Sample;
using Lumyte.UI.Pages.SampleSupport;


UiApplicationBuilder builder = UiApplication.CreateBuilder(args).UseBrowser();
SampleState state = ExamplePages.Configure(builder, context => BrowserProbe.Context = context);
await using UiApplication app = builder.Build();
state.Stop = app.RequestStop;
BrowserProbe.Application = app;
await app.RunAsync();
```

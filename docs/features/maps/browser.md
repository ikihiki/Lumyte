# 地図：ブラウザーで表示する

同梱の小さな地図データを使うので、外部サービスのキーは不要です。

**[ブラウザーで実行](../../../samples/Lumyte.Documentation.Runner/wwwroot/maps/browser/index.html)**（WebGPU対応）

青い水域、穴の開いた赤茶色の建物、濃い縁のある淡い黄色の道路を探してください。実在する地域の地図ではありません。

道路の曲がり角がキャンバスの中央から少しずれるようにドラッグします。ボタンを離し、曲がり角にポインターを置いたままホイールで少し拡大します。画面の中央ではなく、ポインターの下の地点を基準に拡大します。ページ全体が動く場合は、ポインターがキャンバスの外に出ていないか確かめます。

## チャレンジ：拡大すると地図の一部が消えるのはなぜ？

ページを開き直し、キャンバスの中央で最大まで拡大してから、少し縮小します。同じ形が繰り返し現れるところと、背景だけのところがあるのはなぜでしょうか。

<!-- docs:hint -->

実行ページの開発者ツールのコンソールで `lumyteMapsProbe.GetCamera()` を実行すると、経度、緯度、ズームが順に出ます。[実行コード](#実行コード)でタイルの座標 `(ズーム, x, y)` の先頭が 1 のものと 2 のものを数えます。

<!-- docs:answer -->

ズーム 1 では 4 枚のタイルに同じ `fixture` を使います。ズーム 2 では `(2, 1, 1)` の 1 枚しかなく、ほかの場所は背景です。タイルを選ぶ [`SourceZoom`](../../../src/Maps/Lumyte.Maps/MapSession.cs) は小数点以下を切り捨てるので、たとえば 1.75 に戻すと再びズーム 1 の 4 枚が候補になります。

<!-- docs:end -->

- 道路の縁や建物の穴はどう描く？ → [2D で地図を描く](../graphics/drawing2d/map.md)
- ドラッグとホイールをどう受け取る？ → [UI に地図を置く](../ui/map-view.md)
- [同梱タイルの作り方](fixture.md) ／ [ローカル版](README.md) ／ [東京駅周辺の実地図](openfreemap.md)

## 手元での実行と検証

## 実行環境と操作

同じRunnerをIDで起動します。表示されたURLを開いてください。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/browser.md#workflow --port 8000
```

Wasmは全例で共有します。手動publishした場合は `wwwroot` 全体を配信し、`/maps/browser/index.html` を開きます。

Nativeサンプルから手作り試験データをリンクして使用します。OSMのダウンロード、ローカルファイルからのタイル取得、HTTPタイルsource、無制限の空間ストリーミングは使いません。有限の6候補を可視集合と整数取得zoomで選び、ドラッグとポインター基準のホイールズームを利用できます。Browserホストはアプリ資産をlocalhost経由で配信しますが、地図タイルの配信ではありません。

contentは公開`IUiApplicationContent`のhookで`MapSession`を所有し、Resourcesがデコード済みCPU世代を所有します。専用の`InMemoryMvtRegistration`は入力・予約制限を検査してから各タイルをコピーし、SHA256 revisionを固定します。sourceは非公開の不変領域を読取り専用snapshot間で共有します。登録が先行読込みしたタイル領域はアプリ所有であり、sessionごとのdecoder／常駐予算とは別に必要です。profileはprocess全体の上限ではありません。

既存の.NET 10 SDK、wasm-tools、slangc、Chromiumが利用可能な環境で、リポジトリのルートから実行します。サンプルによるツールのインストールは行いません。

```sh
dotnet publish samples/Lumyte.Documentation.Runner -p:LumyteSamplePlatform=Browser -m:1 -c Release -p:PublishTrimmed=true -o artifacts/browser/documentation
node tools/docs/browser-tests/cases/maps.mjs
```

既定の動作確認は実際のタイル採用を要求し、mount済み`MapView`を`UiSurface.Record`と`UiDrawingScene2D`で記録して保持型描画の再利用を検査した後、所有アプリを停止して処理完了を待ちます。ホストGPUのPNGと地図の画素色も必須にする場合は`LUMYTE_MAPS_GPU_CAPTURE=1`を指定します。chromiumがPATHにない場合は`CHROME`に既存のBrowser実行ファイルを指定してください。これは一つの固定試験データでの動作確認であり、一般のMVT／Browser／AOT互換性、性能、無継ぎ目の証拠ではありません。

このサンプルは `UseBrowser(new UiBrowserApplicationOptions { OwnWheelDefaults = true })` でホイール既定動作の所有を明示します。既定は `false` で、一般の埋込みページのスクロールや Ctrl+wheel によるブラウザーズームを変更しません。opt-in 時だけ、表示中・接続中の Maps canvas が入力を受け付ける間、その canvas 上の wheel（Ctrl+wheel を含む）の既定動作を抑止し、地図カメラへ配送します。入力停止・非表示・切離し後や canvas 外の wheel は所有せず、window 全体の `preventDefault` は行いません。Platform を直接使う場合も `BrowserPlatform.CreateAsync(canvas, ownWheelDefaults: true)` で明示できます。

検証スクリプトは CDP の実マウス入力を DOM へ配送し、40×20 論理 pixel のパンと +0.25 zoom のポインター基準を camera の公開観測値で確認します。スクロール可能な埋込みfixtureで通常wheelとCtrl+wheelのカメラ変化、`window.scrollY`・canvas境界・viewport scaleの不変も要求します。これはブラウザーの実イベント経路の検証で、物理マウスや実画面での操作確認とは区別します。

現在の検証では、提示済み入力幾何の公開 hit-test を待ってから CDP 入力を配送します。パン・wheel anchor・取得 zoom 0→1 の追加4枚の採用／再記録は成功しましたが、終了時に `A valid external Instance reference no longer exists.` が報告される未解決条件があります。Browser 全体を合格とは扱いません。raw log と制約は [検証記録](../../../tests/Maps/IMPLEMENTATION-EVIDENCE.md) を参照してください。

MapLibre継続実装のローカル検証では、手書き`MapStyle`を背景・面・線・camera式を含むv8 JSONの読込みへ変更しています。厳格なtrim付きWASM生成で見つかったreflection依存を修正し、生成・実BrowserでのMVT採用・13命令の記録・保持描画再利用まで確認しました。ただし完全な検証はwheelのCDP入力timeoutで失敗しています。入力・終了処理・GPU画素まで合格したものではありません（`/tmp/lumyte-maplibre-browser-final-execution.log`）。

追跡診断では、初回wheelは成功し、パン後の2 animation frameを待つと`A valid external Instance reference no longer exists.`というGPU喪失が見つかりました。検証器はconsoleのwarning/info経由のGPUエラーも失敗として扱い、パン後の描画境界で停止させます。最小DOM・pointer capture・単純WebGPUの対照試験は成功しましたが、地図のBrowser全体試験は未解決です。`node --test tools/docs/browser-tests/cases/browser-diagnostics.test.mjs`で診断分類を確認できます。

後続のGPU時系列で、初回submit自体が未完了のまま約33秒後にdevice lossになることを確認しました。「パンが原因」とは確定していません。`LUMYTE_BROWSER_GPU_TRACE=1`（または既存のsoftware WebGPU gate）で最大2000イベントの観測を有効にし、`LUMYTE_MAPS_GPU_TRACE_PATH`（既定は一時領域の`lumyte-maps-browser-gpu-trace.json`）へ成功・失敗のどちらでも保存します。これは実処理の観測であり、追加のGPU処理・待機・再試行は行いません。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using Lumyte.Maps;
using Lumyte.Maps.Browser.Sample;
using Lumyte.Maps.Mvt;
using Lumyte.Maps.Sample;
using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources;
using Lumyte.Resources.DependencyInjection;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Browser;
using Microsoft.Extensions.DependencyInjection;


byte[] fixture = LocalFixture.CreateTile();
var registration = new InMemoryMvtRegistration("handmade", "v1", new MapTileLoadProfile("browser-sample"), new Dictionary<MapTileId, ReadOnlyMemory<byte>> { [new(0, 0, 0)] = fixture, [new(1, 0, 0)] = fixture, [new(1, 0, 1)] = fixture, [new(1, 1, 0)] = fixture, [new(1, 1, 1)] = fixture, [new(2, 1, 1)] = fixture });
UiApplicationBuilder builder = UiApplication.CreateBuilder(args).UseBrowser(new UiBrowserApplicationOptions { OwnWheelDefaults = true });
builder.Services.AddMemoryManagement();
builder.Services.AddSingleton(registration);
builder.Services.AddResources(resources => resources.UseSource<InMemoryMvtSource>().AddSourcePipeline<MapTileContent, MvtResourceStage>());
builder.UseContent(services => BrowserProbe.Content = new BrowserMapContent(services.GetRequiredService<ResourceManager>(), registration));
await using UiApplication app = builder.Build();
BrowserProbe.Application = app;
await app.RunAsync();
Console.WriteLine("Maps Browser stopped cleanly after bounded in-memory MVT adoption.");
```

## 補助コード 1

<!-- lumyte:declarations -->
```csharp
using Lumyte.Maps.Mvt;
using Lumyte.Maps.UI;
using Lumyte.Resources;
using Lumyte.UI.Application;

namespace Lumyte.Maps.Browser.Sample;

/// <summary>Owns one CPU-only map session through the public application lifetime hooks.</summary>
public sealed class BrowserMapContent : IUiApplicationContent, IUiApplicationGraphicsContent
{
    private readonly MapSession _map;

    /// <summary>Initializes a new instance of the <see cref="BrowserMapContent"/> class.</summary>
    /// <param name="resources">Borrowed application manager.</param>
    /// <param name="registration">Explicit immutable in-memory fixture source registration.</param>
    public BrowserMapContent(ResourceManager resources, InMemoryMvtRegistration registration)
    {
        MapStyle style = MapLibreStyle.Parse(
            """
            {"version":8,"sources":{"handmade":{"type":"vector"}},"layers":[
              {"id":"background","type":"background","paint":{"background-color":"rgb(239.7,237.15,224.4)"}},
              {"id":"water","type":"fill","source":"handmade","source-layer":"water","paint":{"fill-color":"rgb(51,127.5,204)","fill-opacity":["interpolate",["linear"],["zoom"],0,0.6,2,0.6]}},
              {"id":"buildings","type":"fill","source":"handmade","source-layer":"buildings","paint":{"fill-color":"rgb(178.5,76.5,51)","fill-opacity":0.7}},
              {"id":"roads-casing","type":"line","source":"handmade","source-layer":"roads","paint":{"line-color":"rgb(51,51,51)","line-width":12}},
              {"id":"roads","type":"line","source":"handmade","source-layer":"roads","paint":{"line-color":"rgb(255,229.5,153)","line-width":7}}
            ]}
            """,
            MvtDecoder.SchemaId,
            "maplibre-browser-v1",
            "handmade");
        _map = new(resources, new FixtureTileSet(registration), style, new MapSessionOptions { SelectVisibleTiles = true }, [new(0, 0, 0), new(1, 0, 0), new(1, 0, 1), new(1, 1, 0), new(1, 1, 1), new(2, 1, 1)]);
        _map.SetCamera(new(0, 0, 0));
    }

    /// <summary>Gets the adopted finite-universe tile count.</summary>
    public int PublishedTiles => _map.PublishedTiles;

    /// <summary>Gets the current interaction camera for the bounded smoke oracle.</summary>
    public MapCamera Camera => _map.Camera;

    /// <summary>Gets a value indicating whether the in-memory tile was adopted for the bounded smoke oracle.</summary>
    public bool HasLoadedTile => _map.PublishedTiles > 0;

    /// <inheritdoc/>
    public bool IsStopped => _map.IsStopped;

    /// <inheritdoc/>
    public ValueTask InitializeAsync(UiApplicationWindowContext context, CancellationToken cancellationToken)
    {
        BrowserProbe.Context = context;
        return context.View.SetInitialRootAsync(new MapView { Session = _map, ClipToBounds = true, TestId = "map" }, cancellationToken);
    }

    /// <inheritdoc/>
    public void Advance() => _map.Advance();

    /// <inheritdoc/>
    public void BeginStop() => _map.BeginStop();

    /// <inheritdoc/>
    public ValueTask RetireAsync() => _map.DisposeAsync();

    /// <inheritdoc/>
    public ValueTask ReleaseAsync() => ValueTask.CompletedTask;

    /// <inheritdoc/>
    public ValueTask RebuildGraphicsAsync(UiApplicationWindowContext context) => ValueTask.CompletedTask;

    private sealed class FixtureTileSet(InMemoryMvtRegistration registration) : MapTileSet(
        "handmade", "v1", MvtDecoder.SchemaId, 0, 2, "Hand-authored Lumyte fixture; no OSM data", registration.Profile)
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => registration.GetKey(id);
    }
}
```

## 補助コード 2

<!-- lumyte:declarations -->
```csharp
using System.Runtime.InteropServices.JavaScript;
using Lumyte.Graphics.Drawing2D;
using Lumyte.UI;
using Lumyte.UI.Application;
using Lumyte.UI.Automation;

namespace Lumyte.Maps.Browser.Sample;

/// <summary>Exports observable adoption and actual host GPU capture for the bounded browser smoke.</summary>
public static partial class BrowserProbe
{
    internal static BrowserMapContent? Content { get; set; }

    internal static UiApplication? Application { get; set; }

    internal static UiApplicationWindowContext? Context { get; set; }

    /// <summary>Gets whether a decoded tile was actually adopted, rather than merely dispatching a request.</summary>
    /// <returns>Whether the session has published its tile.</returns>
    [JSExport]
    public static bool HasLoadedTile() => Content?.HasLoadedTile == true;

    /// <summary>Reads actual terminally adopted tiles after viewport demand changes.</summary>
    /// <returns>The published tile count.</returns>
    [JSExport]
    public static int GetPublishedTiles() => Content?.PublishedTiles ?? 0;

    /// <summary>Reads the camera after real DOM input has passed through the application host.</summary>
    /// <returns>Longitude, latitude and zoom using invariant culture.</returns>
    [JSExport]
    public static string GetCamera() => FormattableString.Invariant($"{Content!.Camera.Longitude},{Content.Camera.Latitude},{Content.Camera.Zoom}");

    /// <summary>Observes committed presentation geometry before injecting physical input into the host.</summary>
    /// <returns>Whether the normal public window hit-test can address the map's presented center.</returns>
    [JSExport]
    public static async Task<bool> HasPresentedInputAsync() => await Application!.Dispatcher.InvokeAsync(() =>
    {
        UiApplicationWindowContext context = Context!;
        return context.Windows.TryGetSnapshot(context.Window, out Lumyte.UI.Windowing.UiWindowSnapshot? snapshot) && snapshot is not null
            && context.Windows.HitTest(snapshot.PresentationRoot, snapshot.ClientSize / 2) is not null;
    });

    /// <summary>Gets current lifecycle diagnostics.</summary>
    /// <returns>Application state and failure.</returns>
    [JSExport]
    public static string GetState() => $"{Application?.State}; {Application?.Failure}";

    /// <summary>Records the mounted application map through both public UI drawing paths.</summary>
    /// <returns>The direct command count after checking retained recording and reuse.</returns>
    [JSExport]
    public static async Task<int> RecordUiAsync() => await Application!.Dispatcher.InvokeAsync(() =>
    {
        UiSurface surface = Context!.View.CurrentSurface!;
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        DrawList2D commands = canvas.End();
        using UiDrawingScene2D drawing = surface.CreateDrawingScene();
        drawing.Update();
        if (drawing.LastRecordingCount != 1 || commands.Count < 5)
        {
            throw new InvalidOperationException("The adopted map must record background, polygons and road strokes.");
        }

        drawing.Update();
        if (drawing.LastRecordingCount != 0)
        {
            throw new InvalidOperationException("The unchanged mounted map must reuse retained drawing.");
        }

        return commands.Count;
    });

    /// <summary>Captures the map through the application's automation host.</summary>
    /// <returns>Base64 GPU PNG.</returns>
    [JSExport]
    public static async Task<string> CapturePngAsync()
    {
        var page = new UiAutomationPage(Context?.Automation ?? throw new InvalidOperationException("The map has not initialized."), new() { Timeout = TimeSpan.FromSeconds(30) });
        return Convert.ToBase64String(await page.ScreenshotAsync());
    }

    /// <summary>Requests owner-queued stop without retaining an exported promise across runtime shutdown.</summary>
    [JSExport]
    public static void RequestStop() => Context!.RequestStop();
}
```

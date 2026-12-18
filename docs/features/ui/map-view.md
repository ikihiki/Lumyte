# UI：地図を表示・操作する（MapView）

`MapView` は地図を UI の一部として配置し、表示サイズの変更、ドラッグ、ホイール操作を [MapSession](../graphics/drawing2d/map.md) に伝える部品です。道路の線幅や建物の色は、部品のテーマではなく地図のスタイルで決めます。

## Playground

地図をドラッグすると `longitude`（経度）と `latitude`（緯度）が変わります。ホイールでポインターの位置を基準に拡大・縮小できます。タッチ画面では `mapZoom` でも同じ地図を拡大できます。道を見失ったらリセットしてください。

<!-- lumyte:example id=map-view kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Maps;
using Lumyte.Maps.UI;
using Lumyte.Mathematics.Colors;
using Lumyte.UI;

float longitude = 0;
float latitude = 0;
float mapZoom = 0;

var sample = new PreviewMap();
var map = sample.Session;
var surface = new UiSurface(new MapView
{
    Session = map,
    Rendering = MapRenderingMode.Canvas,
    ClipToBounds = true,
});
surface.SetViewport(new Vector2(320, 180));
surface.UpdateLayout();

void Draw(Canvas2D canvas)
{
    map.SetCamera(new MapCamera(longitude, latitude, mapZoom));
    map.Advance();
    surface.UpdateLayout();
    surface.Record(canvas);
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(longitude, latitude), SRgba<float>.White, revision),
    dispose: () => { surface.Dispose(); sample.Dispose(); },
    prepare: sample.PrepareAsync)
    .WithInput(input =>
    {
        surface.Dispatch(input);
        longitude = (float)map.Camera.Longitude;
        latitude = (float)map.Camera.Latitude;
        mapZoom = (float)map.Camera.Zoom;
        revision++;
    });
```

<!-- lumyte:verify -->
```csharp
example.PrepareAsync().GetAwaiter().GetResult();
if (example.Record().Count < 5) throw new InvalidOperationException("MapView drawing");
example.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(160, 90)));
example.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(192, 90)));
example.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(192, 90)));
if (example.Snapshot.Position.X >= 0) throw new InvalidOperationException("MapView pan");
example.Dispatch(new UiWheelInput(new(240, 90), new(0, -80)));
if (example.Snapshot.Position.X <= -22.5f) throw new InvalidOperationException("MapView zoom anchor");
```

`PreviewMap` は 1 枚の固定タイルを用意します。拡大しても新しい地物は増えません。入力は実際の `UiSurface` と `MapView` が処理し、記録された図形だけをブラウザーの Canvas に描きます。WebGPU は不要です。

**[地図を開く](../../../samples/Lumyte.Documentation.Runner/wwwroot/maps/browser/index.html)**（WebGPU） ／ [デスクトップで起動する](../maps/README.md#ローカルfixture)

淡い黄色の道路の曲がり角を画面の中央から少しずらすようにドラッグします。ボタンを離し、曲がり角にポインターを置いたままホイールを回します。画面の中心ではなく、その地点を基準に拡大・縮小します。

## 画面に置く

標準の `Compose` のファクトリーではなく、[Lumyte.Maps.UI](../../../src/Maps/Lumyte.Maps.UI/README.md) の `MapView` を直接作ります。上の例では、アプリが用意したセッションを部品に渡し、`UiSurface` のルートに置きます。

[ブラウザー版の実行コード](../maps/browser.md#補助コード-1)では、`InitializeAsync` でこの部品をウィンドウのルートに置きます。画面の一部にする場合は、[レイアウト](layout.md)で幅と高さが確保される場所に置きます。`ClipToBounds` は部品の枠から出る描画を切り取ります。

## 表示を誰が担当するか

- **Canvas（既定）**：UI のキャンバスに[地図の描画命令](../graphics/drawing2d/map.md)を記録します。自分でもう一度 `map.Record` を呼ぶ必要はありません。
- **Tiled**：部品がタイルごとの画像を準備し、完成した画像を UI の中に合成します。予算などを指定する `TileLayer` はこのモード専用です。
- **External**：部品は入力と表示サイズだけを扱います。別の描画処理を用意しないと、地図は表示されません。

## 入力と更新の流れ

ドラッグ中は [MapElement](../../../src/Maps/Lumyte.Maps.UI/MapElement.cs) がポインターを捕まえ、移動量を `Pan` に渡します。ホイールでは部品内の位置を `ZoomAt` に渡します。同じ入力をアプリからも渡すと二重に動きます。

`Session` は部品が借りているだけです。アプリは所有スレッドで毎フレーム `map.Advance()` を呼びます。同じ地図の中心を変えるだけなら `SetCamera` を使い、別のセッションに替える場合は部品を作り直して[識別子も変えます](concepts/lifecycle.md)。

画面から部品を外してもセッションは破棄されません。アプリ終了時は `BeginStop()` で新しい取得を止め、停止処理と GPU の使用が終わってから所有者が `DisposeAsync()` を待ちます。

[パンとズームを試す](../maps/browser.md) ／ [2D で地図を描く](../graphics/drawing2d/map.md)

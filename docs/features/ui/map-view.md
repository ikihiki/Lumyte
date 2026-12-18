# UI：地図を表示・操作する（MapView）

`MapView` は地図を UI の一部として配置し、表示サイズの変更、ドラッグ、ホイール操作を [MapSession](../graphics/drawing2d/map.md) に伝える部品です。道路の線幅や建物の色は、部品のテーマではなく地図のスタイルで決めます。

**[地図を開く](../../../samples/Lumyte.Documentation.Runner/wwwroot/maps/browser/index.html)**（WebGPU） ／ [デスクトップで起動する](../maps/README.md#ローカルfixture)

淡い黄色の道路の曲がり角を画面の中央から少しずらすようにドラッグします。ボタンを離し、曲がり角にポインターを置いたままホイールを回します。画面の中心ではなく、その地点を基準に拡大・縮小します。

## 画面に置く

標準の `Compose` のファクトリーではなく、[Lumyte.Maps.UI](../../../src/Maps/Lumyte.Maps.UI/README.md) の `MapView` を直接作ります。次の例は、アプリが用意したセッションを受け取って UI ツリーに置く部品を返します。

```csharp
using Lumyte.Maps;
using Lumyte.Maps.UI;

static MapView CreateMapView(MapSession map) => new MapView
{
    Session = map,
    Rendering = MapRenderingMode.Canvas,
    ClipToBounds = true,
};
```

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

# MapView と地図の表示

`MapView` は呼び出し側が所有する `MapSession` を借ります。宣言時に I/O は始まりません。アプリケーションは所有スレッドで毎フレーム `map.Advance()` を呼び、終了時に `BeginStop()` と非同期の破棄を行います。入力、パン、ホイールの基準点、レイアウトによる表示サイズの更新は `MapElement` が担当します。

```csharp
var view = new MapView
{
    Session = map,
    Rendering = MapRenderingMode.Tiled,
    ClipToBounds = true,
};
```

| `Rendering` | 表示方法 |
| --- | --- |
| `Canvas`（既定） | UI の Canvas に地図を記録します。 |
| `Tiled` | 要素ごとに文字コンテキスト、描画ワーカー、タイル表示領域を持ち、完成した画像を UI の描画順で合成します。画像レイヤーが使えない記録では Canvas に戻ります。 |
| `External` | 入力と表示サイズだけを管理し、アプリケーションが描画します。従来の `RecordDrawing = false` と同じです。 |

`Tiled` では UI ホストがフレームの取得、送信通知、GPU が読み終えた画像の返却を行います。アプリケーションで同じセッションに別の `MapTileViewport` を接続する必要はありません。既定の図形描画は GPU 走査線です。タイルの予算と描画部品を変えるには `MapView` の初期化時に以下のように設定します。

```csharp
TileLayer = new MapTileLayerOptions
{
    Viewport = new() { RetentionRadius = 4 },
    CreatePipeline = () => new DrawingPipelineBuilder2D()
        .Use(DrawingPipelineComponents2D.Standard)
        .UsePreparedContent(),
},
```

描画部品は `Lumyte.Graphics.Drawing2D.RenderGraph` にあります。設定を変更するとレイヤーを作り直すため、再構築のたびに変わるデリゲートを渡すのは避けてください。`FrameCompleted` では完了後の統計を取得できます。画像は含みません。

同じセッションを同時に表示できるのは一か所です。複数の地図には個別のセッションを渡してください。マウント中にセッションを交換する場合は要素の識別子も変更します。取り外すと購読と表示先の接続が解除され、古いフレームの読み取り中でも別の表示先に接続できます。セッションの所有権は呼び出し側に残ります。

[タイルの準備と予算](../Lumyte.Maps/README.md#タイル単位の準備と表示) ／ [サンプル](../../../samples/Lumyte.Maps.Sample/README.md) ／ [検証手順](../../../tests/Maps/README.md)

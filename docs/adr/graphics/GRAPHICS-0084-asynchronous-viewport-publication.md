# ADR-GRAPHICS-0084: 非同期で準備した描画内容をViewportへ公開する

- 状態: 採用
- 日付: 2026-12-11
- 基準コミット: `f9aff5bd389e9915685b39f763a44cedd0b4cc4a`
- 変更関係: 独立した追加
- 継続する判断: [GRAPHICS-0080のScene所有Viewport](GRAPHICS-0080-element-resident-virtual-viewport.md#決定)、[GRAPHICS-0079の汎用仮想化](GRAPHICS-0079-viewport-driven-virtual-content.md#決定)

## 背景

文字や画像を含む仮想スクロールでは、CPU内容が存在してもGPU画像の準備が完了していない場合がある。準備途中の内容をそのまま公開すると重い代替描画や部分的な表示が発生する。準備を非同期で進め、前の表示と配置を維持したまま完了済み内容だけを採用する必要がある。

基準の`src/Core/Lumyte.Virtualization/VirtualViewport.cs`の`AdvanceAsync`はproducerを待たず、取消・遅延結果の回収・予算管理を行う。`src/Graphics/Lumyte.Graphics.Drawing2D/Retained/DrawingViewport2D.cs`の`ReplaceContent`は完成済み命令を同期採用する。この間に、非同期の通常命令列を受け取る境界を追加する。

## 決定

Scene所有Viewportに非同期置換要求と完了結果の公開を追加する。producerは通常の不変`DrawList2D`を返し、Sceneは借用外のowner操作でだけ内容を置き換える。生成処理やGPU画像の管理をSceneに移さず、汎用仮想化のCPU準備と画像所有者のGPU準備をadapterで結ぶ。

### 利用者の変更前・変更後

従来は呼び出し側が完了を待ってからSceneを編集する。

```csharp
DrawList2D complete = await PrepareContentAsync(token);
viewport.ReplaceContent(node, complete, bounds);
```

追加するAPIでは待機を表示ループから外す。nodeには以前の準備済み内容か、呼び出し側で作ったアイコンを登録済みとする。

```csharp
viewport.QueueContent(node, PrepareContentAsync(token).AsTask(), bounds);
// フレーム間。未完了なら現在の内容を残す。
viewport.PublishPreparedContent();
viewport.SetCamera(camera); // 内容の準備待ちでも移動・拡大・縮小できる。
using DrawingSceneReadLease2D read = scene.Borrow();
// readを既存RendererとSessionへ渡す。
```

### 公開APIと所有

名前空間は`Lumyte.Graphics.Drawing2D`とする。

```csharp
public sealed class DrawingViewport2D
{
    public void QueueContent(DrawingNodeId2D node,
        Task<DrawList2D> content, Rect2D? localBounds = null);
    public int PublishPreparedContent();
}
```

要求は直下の一nodeにつき一つとし、後の要求、同期置換、node削除、Scene解放で古い結果の公開を禁止する。完了時に命令列の外部資源leaseを取得し、公開時はSceneへ引き継ぎ、破棄時は解放する。遅延完了でも資源を回収し、削除したIDを再利用しても古い内容を採用しない。

producerの共有処理をSceneから取り消さない。producerは独自のtokenで終了を制御し、返した命令の資源を完了結果の消費まで有効にする。Sceneは解放後も未完了producerを同期的に待たないため、producer側が終了しない場合のtask寿命は呼び出し側の責務になる。

`PublishPreparedContent`は未完了taskを待たず、採用した件数を返す。失敗・取消は旧内容を保持して一度だけ例外を伝える。複数nodeの一括transactionは保証しない。live borrow中の要求・公開は既存Sceneと同じく拒否する。

```csharp
viewport.QueueContent(node, failedTask, bounds);
try
{
    viewport.PublishPreparedContent();
}
catch (InvalidOperationException)
{
    // このnodeの以前の内容を維持する。再要求かエラー表示を選べる。
}
```

### Mapへの適用

Mapは文字の事前生成を要求し、Try取得で文字列全体が準備できた時点で公開する。初回未準備は小さな矩形のアイコンで位置を示す。更新中は旧内容を残し、同じstyleのzoom変更では新しい倍率に必要な文字資産を先に確認し、未準備なら前の地図をcamera transformで拡大・縮小する。元の地図データ自体がない領域を復元できる保証は設けない。

汎用`VirtualViewport`は既存の非同期producer契約を維持する。CPU ReadyとGPU描画可能を区別し、adapterは必要な画像が揃うまで完成命令として公開しない。Text contextの操作を直列にするため、MapはTextのTry取得とフレーム間の進行を使用し、同じcontextへ複数のawait取得を並行発行しない。

## 検討した代替案

- 描画中に準備完了をawaitする案は、入力応答とフレーム時間をproducerの遅延へ結び付けるため採用しない。
- Sceneをworkerから直接編集する案は、borrow中の不変性と結果の世代管理が複雑になるため採用しない。
- 未準備文字を一時pathにする案は互換APIに残すが、Mapの待機表現には使わない。

## 結果と影響

準備の遅延を表示から分離し、移動・拡大・縮小中も完成済み内容を利用できる。初回はアイコン表示となり、完成まで文字の読めない期間がある。生成量そのものやGPU描画時間を減らす判断ではないため、非同期化だけで60fpsを保証しない。

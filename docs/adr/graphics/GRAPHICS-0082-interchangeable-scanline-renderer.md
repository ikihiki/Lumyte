# ADR-GRAPHICS-0082: 共通RendererでGPU走査線を選択する

- 状態: 採用
- 日付: 2026-12-10
- 基準コミット: `9d486767`
- 変更関係: 具体化
- 継続する判断: [GRAPHICS-0080の決定](GRAPHICS-0080-element-resident-virtual-viewport.md#決定)、[GRAPHICS-0081の決定](GRAPHICS-0081-drawing2d-pipeline-session.md#決定)

## 背景

Scene所有Viewportを使う利用者は、描画方式を変更するために命令列、カメラ、実行管理を書き換えたくない。基準時点の`StandardDrawingPipelineBuilder2D.Build(GraphicsPipelineSession)`は共通の`DrawingRenderer2D`を生成し、Rendererが専用資産を保持する。この所有権をGPU走査線でも継続する。

## 決定

生成時のラスタライズ方針としてGPU走査線を選択する。戻り値、入力、Sceneの借用、Sessionの実行完了契約を共通にする。Mapは通常の2D形状を記録し、走査線の行データやGPUバッファを管理しない。

### 利用者の変更前・変更後

変更前は標準方式を選ぶBuilderだけを公開する。変更後は同じBuilderの設定でGPU走査線を選ぶ。利用側の命令列、Viewport操作、Sceneの借用、AppendToとSession実行の記述は変わらない。

```csharp
using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D
{
    Rasterization = DrawingRasterization2D.GpuScanline,
}.Build(session);
// Standardを選んでも同じScene、target、resourcesをAppendToへ渡す。
```

### 公開APIと契約

名前空間は`Lumyte.Graphics.Drawing2D.RenderGraph`とする。

| 追加API | 契約 |
| --- | --- |
| `DrawingRasterization2D.Standard` | 既定の描画部品を使う |
| `DrawingRasterization2D.GpuScanline` | 対応する単色パスにGPU走査線とGPU patch strokeを使う |
| `StandardDrawingPipelineBuilder2D.Rasterization { get; init; }` | Renderer生成時に方式を固定する。不正な列挙値はBuild時に拒否する |

非対応の命令やclipは標準部品へ渡し、元の描画順序を保つ。方式の選択は別Sessionの起動や独自submissionの生成を意味しない。GPU資産の解放には共通Sessionの実GPU完了通知を使う。

Viewport要素の命令と位置を分離し、位置だけの変更ではCPU解析とGPUジオメトリを保持する。画面外の要素も予算内で保持し、要素の削除、内容変更、容量超過による退避では、その資産のCPU準備とGPUバッファを一緒に解放する。元のScene命令列の所有権はSceneに残る。

### Mapとの接続

`Lumyte.Maps.MapDrawingScene2D`は借用した`MapSession`から通常の`DrawingScene2D`へタイルローカルな命令を登録する。自身でSceneを所有するコンストラクターと、既存Scene内にMapグループを追加するコンストラクターを設ける。

`Update()`はMap操作と直列化して呼び、読み取りleaseがある間は拒否する。`Scene`、`Node`、`ViewportSize`を公開し、`RetainedTiles`、`RetainedCpuBytes`、`ContentBuilds`、`Evictions`で保持状態を観測できる。CPU予算`MaxCpuBytes`は正値とし、可視内容だけで収まらない場合は例外にする。Disposeは自身の登録を削除する。借用Map、Scene、フォント等は、それぞれの所有者が解放する。

ズームでは画面上の線幅を維持するためMapのローカル命令を更新する。新しいタイルの取得待ちには以前の登録を再投影する。

## 検討した代替案

独立したGPU走査線実行器は実験コードをそのまま使えるが、SceneとSessionの所有権や完了処理を二重に実装する必要がある。Mapに方式を選択させる案はMapの命令生成とラスタライズ方式を結び付ける。どちらも採用しない。

## 結果と影響

利用者はBuilderの設定だけで方式を交換できる。準備方式ごとの適用条件、容量管理、再利用判定は2D側の責務となる。画素の一致、描画順序、画面外からの復帰、資産退役を方式ごとに検証する。共通APIであることだけでは、同じ性能や画質を保証しない。

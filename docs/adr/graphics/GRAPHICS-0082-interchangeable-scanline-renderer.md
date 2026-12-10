# ADR-GRAPHICS-0082: Builderで交換可能な描画部品を構成する

- 状態: 採用
- 日付: 2026-12-10
- 基準コミット: `9d486767`
- 変更関係: 具体化
- 継続する判断: [GRAPHICS-0080の決定](GRAPHICS-0080-element-resident-virtual-viewport.md#決定)、[GRAPHICS-0081の決定](GRAPHICS-0081-drawing2d-pipeline-session.md#決定)

## 背景

Scene所有Viewportを使う利用者は、命令列やカメラを変えずに描画部品を交換したい。基準時点の`DrawingPipelineBuilder2D.Select`と`SelectCommand`はTemplateの部品構成を選べるが、`DrawingRenderer2D.ValidateRetainedAdmission`は選択ルールを持つRendererの保持Scene入力を拒否する。即時入力と保持Sceneで共通の部品選択と資産所有権が必要である。

## 決定

Builderが不変の描画部品定義を選択し、Rendererは選択された部品を共通のSessionへ展開する。Rendererに方式のenumやGPU走査線専用の分岐を置かない。部品定義と命令列、部品が作るCPU準備・GPU資産を分離し、実行ごとの資産はRenderer配下で保持する。

### 利用者の変更前・変更後

変更前は標準方式のRendererを生成する。保持Sceneでは独自の選択ルールを使えない。

```csharp
using DrawingRenderer2D renderer =
    new StandardDrawingPipelineBuilder2D().Build(session);
```

変更後はBuilderへ部品を渡す。Scene、Viewport、target、resourcesとSessionの実行方法は同じである。

```csharp
using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D()
    .Use(DrawingPipelineComponents2D.GpuScanline)
    .Build(session);
```

単色パスだけをGPU走査線へ渡す場合は、命令ごとの部品選択を使う。標準部品と走査線部品が同じ要素に混在しても元の順序で描画する。

```csharp
using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D()
    .Use(DrawingPipelineComponents2D.Standard)
    .SelectCommand(command => command is FillPathCommand2D,
        DrawingPipelineComponents2D.GpuScanline)
    .Build(session);
```

### 選択と保持の契約

`Use`は既定の部品を設定する。`Select`は命令列全体に対する最初の一致を採用し、`SelectCommand`より優先する。Sceneでは一要素の命令列を一つのrecordingとして選択する。全体ルールが一致しない場合、各命令へ最初に一致する命令ルールを適用し、一致がなければ既定の部品を使う。連続した同じ部品の命令を一つのrunにまとめ、要素間とrun間の描画順序を保つ。

Buildは部品と選択ルールの構成を固定する。Builderへの後続変更は生成済みRendererへ影響しない。述語は記録時に評価するため、その評価結果が変われば対応する準備資産も入れ替える。述語は借用した命令列を保持してはならない。

各部品は独立した保持領域を使い、同じ部品が一要素に複数回登場しても資産を上書きしない。位置だけの変更と画面外からの復帰ではCPU準備とGPUジオメトリを保持する。要素削除、内容変更、部品選択の変更では対応資産を解放し、GPUの完了通知と容量予約は共通Sessionへ接続する。部品定義を複数Rendererで共有しても実行資産は共有しない。

GPU走査線部品は単色パスのfillとGPU patch strokeを処理し、非対応の命令やclipは標準部品へ渡す。即時のnative準備には`GraphicsPipelineSession.ExecuteAsync`を使う。レイヤーや明示的な画像入力を持つ即時入力は標準Template部品へ展開する。外部のcommand bufferによる完了を推測しない。

### 公開APIと差分

名前空間は`Lumyte.Graphics.Drawing2D.RenderGraph`とする。

| API | 契約 |
| --- | --- |
| `DrawingPipelineComponent2D(compose)` | 共通の型付きStageを構成する不変の部品定義。native資産を所有しない |
| `DrawingPipelineComponents2D.Standard` | 標準の準備・転送・描画部品 |
| `DrawingPipelineComponents2D.GpuScanline` | GPU走査線とGPU patch stroke、および標準fallbackの部品 |
| `DrawingPipelineBuilder2D.Use(component)` | 未一致入力の既定部品を指定する |
| `Select(matches, component)` | recording全体に対する部品選択を追加する |
| `SelectCommand(matches, component)` | 命令単位の部品選択を追加する |
| 既存のdelegate形式の`Select`と`SelectCommand` | 同じ部品定義へ変換し、保持Sceneでも適用する |
| `StandardDrawingPipelineBuilder2D.Build(session)` | 標準部品を選ぶ簡易Builderとして維持する |

引数がnullの構成はBuilderで拒否する。異なるSessionへのRenderer使用と、保持Sceneの借用中の変更は従来と同じく拒否する。描画部品のための`DrawingRasterization2D`と`Rasterization`設定は公開しない。

### Mapとの接続

`Lumyte.Maps.MapDrawingScene2D`は借用した`MapSession`から通常の`DrawingScene2D`へタイルローカルな命令を登録する。自身でSceneを所有するコンストラクターと、既存Scene内にMapグループを追加するコンストラクターを設ける。Mapは走査線の行データやGPUバッファを管理しない。

`Update()`はMap操作と直列化して呼び、読み取りleaseがある間は拒否する。`Scene`、`Node`、`ViewportSize`を公開し、`RetainedTiles`、`RetainedCpuBytes`、`ContentBuilds`、`Evictions`で保持状態を観測できる。CPU予算`MaxCpuBytes`は正値とし、可視内容だけで収まらない場合は例外にする。Disposeは自身の登録を削除する。借用Map、Scene、フォント等は、それぞれの所有者が解放する。

ズームでは画面上の線幅を維持するためMapのローカル命令を更新する。新しいタイルの取得待ちには以前の登録を再投影する。

## 検討した代替案

Renderer内のenumによる方式分岐は既知の方式だけを簡単に選べるが、新方式の追加にRenderer本体の変更が必要となり、Builderの選択経路も二重になる。独立したGPU走査線実行器はSceneとSessionの寿命・完了処理を二重に実装する必要がある。どちらも採用しない。

## 結果と影響

即時命令と保持Sceneの両方で同じBuilderの部品選択を使える。方式固有の準備資産は部品が保持し、選択結果の変更、命令runの保持、描画順序の管理は共通経路の責務となる。画素の一致と資産退役は部品の組み合わせごとに検証し、APIの共通化だけで同じ性能や画質を保証しない。

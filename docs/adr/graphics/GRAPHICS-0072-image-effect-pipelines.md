# ADR-GRAPHICS-0072: 画像エフェクトの依存実行を共通パイプラインへ移す

- 状態: 採用
- 日付: 2026-12-04
- 基準コミット: `00bb8d4d5cd43d403d1271db43fc7d9a9378c4d2`
- 変更関係: 一部変更
- 変更元: [GRAPHICS-0017](GRAPHICS-0017-image-effects.md)の「定義とRenderGraphへの変換」
- 変更対象: エフェクトDAGの解析・入力束縛・演算配送
- 継続する判断: linear premultiplied画像、領域計算、同一graph内の資源、既存shader、RenderGraphのbarrier・allocation・record・寿命

## 背景

画像エフェクトを再利用する利用者は、固定の演算依存と、frameごとの画像・準備資源を分けて扱いたい。基準実装のImageEffectRenderGraphExtensions.AppendEffectsWithContextは毎回DAGを再帰的に走査し、演算配送と領域・semantic検証を一つの処理で行っている。

基準ソースは`src/Graphics/Lumyte.Graphics.ImageEffects`のImageEffectGraph・ImageEffectRenderGraphExtensions・ImageEffectsGraphContextと、`src/Core/Lumyte.Pipelines`のPipelineTemplate・CompiledPipelinePlanである。GPU passの依存と画像演算の依存は異なり、AppendPassesの終了はGPU完了ではない。

## 決定

画像エフェクトの固定トポロジーを再利用可能なImageEffectPipelineへ解析し、各Appendでは型付きEnvironmentを受け取る共通のCompiledPipelinePlanで演算を配送する。GPU passの生成先は既存RenderGraphのままとし、画像演算の再帰Visitを共通の依存実行へ置き換える。

### 利用者の変更前・変更後

以下は同じsource画像へぼかしを追加する部分で、graphのdevice設定、最終出力指定、Compile・Record・Submit・GPU完了後のDisposeは呼び出し側の既存処理とする。usingはLumyte.Graphics.ImageEffectsとする。

変更前の実API:

```csharp
var effects = ImageEffectGraph.Create(
    new GaussianBlurEffect(3, 3), ImageEffectGraph.Source());
EffectImage output = graph.AppendEffects(effects, source);
```

変更後は定義の解析を明示して、別graphへ同じパイプラインを適用できる。

```csharp
var effects = ImageEffectGraph.Create(
    new GaussianBlurEffect(3, 3), ImageEffectGraph.Source());
ImageEffectPipeline pipeline = effects.Compile();
EffectImage output = graph.AppendEffectPipeline(pipeline, source);
```

既存のAppendEffects呼出しも同じ共通パイプライン経路へ移す。ImageEffectGraph.Compileは解析結果を一度だけ作って共有するが、出力画像やGPU資源は共有しない。単一の任意入力数effectもImageEffectPipeline.Create(effect)で解析でき、AppendEffectPipelineへ順序付き画像を渡す。既存AppendEffectもこの経路を使う。

### コンパイルと実行の境界

```text
ImageEffectGraph / ImageEffectDefinition
 → 固定演算・入力index・共通PipelineTemplate
 → AppendごとのEnvironment（graph、context、画像slot）
 → CompiledPipelinePlan<Environment>.ExecuteAsync
 → 入力が揃った演算のAppendPasses
 → 同じRenderGraphのpass群とEffectImage
 → 呼出側がCompile・Record・Submit・完了待機
```

- **解析**: sourceと演算の参照identityをindexへ変換する。同じnodeは一度だけ解析し、各入力の順序を保存する。共有入力へのSuccess依存は重複させない。解析時にはAppendPassesを呼ばず、device・native画像・graph-local handleを保持しない。effectの不変パラメーターとdelegate captureは既存契約どおり作者が不変性を保証する借用品である。
- **入力**: graph由来のパイプラインは従来どおり一つのsource画像を束縛し、全Source葉で共有する。sourceを使わないgeneratorでも、そのsourceのsemanticを従来どおり受け取る。Create(effect)はそのeffectのInputCount個の独立入力を受け取り、0入力generatorではcontextのsemanticを使う。複数画像の一枚への合成はそのeffectの一演算であり、packing用GPU passは足さない。
- **各回の実行**: 新しい共通plan、型付きEffectImage slot、Environmentを作る。全入力の数・正の領域・semantic・所属graphとcontextのdeviceを検査してから演算を開始する。生成した出力も宣言した領域・semantic・同じgraphの所属と一致しなければ公開しない。
- **同期境界**: このplanが進めるのはCPU上のpass宣言であり、既存のAppendPassesは同期処理である。実行中のValueTaskを同期waitせず、inline完了だけを観測する。共通planのEnvironment型はCPU準備用で、GPU完了やCommandBufferを表さない。独立したExecution runtimeやGPU schedulerは作らない。
- **容量**: 深さ256・異なるnode4096を維持する。固定入力indexの総数は262144までとし、copy前に計数する。単一effectの独立入力もsource stageと結果stageを含め4096以内に収める。過大な定義は解析で拒否し、GPU資源準備へ入らない。

### 所有・失敗・互換性

- ImageEffectPipelineは不変のCPU定義でありDispose・Reset・GPU結果cacheを持たない。別の入力・graphへ再利用できるが、同じRenderGraphを並行して変更してよいという保証ではない。
- 固定GPU資源は従来どおり準備開始前からgraphへRetainしたEffectPreparationContextが所有する。外部contextを使う入口は呼出側が所有する。途中失敗はcontextを閉じ、部分graphをdiscardする。Dispose失敗は同じownerから再試行し、失敗した資源を失わない。
- 共通planをDisposeしてもGPU資源は解放しない。宣言後のGPU culling・barrier・allocation・実記録・送信と完了待機は既存RenderGraphと呼出側の責務である。
- source boundsの逆伝播、blur軸の分解、既存のdraw・shader数値処理は変えない。エフェクトの出力はgraph-local handleのままであり、native画像を再importして依存を切らない。

### 公開API差分

```diff
 namespace Lumyte.Graphics.ImageEffects
 {
     public sealed class ImageEffectGraph
     {
+        // 固定トポロジーを一度解析し、GPU状態を持たない再利用定義を返す。
+        public ImageEffectPipeline Compile();
     }
+    public sealed class ImageEffectPipeline
+    {
+        public int StageCount { get; }
+        public int InputCount { get; }
+        // 任意入力数effect一つを共通パイプラインとして解析する。
+        public static ImageEffectPipeline Create(ImageEffectDefinition effect);
+    }
     public static class ImageEffectRenderGraphExtensions
     {
+        public static EffectImage AppendEffectPipeline(this RenderGraph plan,
+            ImageEffectPipeline pipeline, params EffectImage[] inputs);
+        // 呼出側はcontextを事前所有し、失敗時も回収する。
+        public static EffectImage AppendEffectPipelineWithContext(this RenderGraph plan,
+            ImageEffectPipeline pipeline, EffectPreparationContext context, params EffectImage[] inputs);
     }
 }
```

上記RenderGraphはLumyte.Graphics.RenderGraph.RenderGraphを指す。既存のAppendEffects・AppendEffect・AppendEffectsWithContext・AppendEffectWithContextのシグネチャは維持し、内部経路だけを移す。

## 検討した代替案

- 再帰Visitを残して外側だけpipelineと命名する: 互換移行は容易だが、依存実行が共通planへ移らない。共通PipelineTemplateと一回実行状態へ実際にlowerする。
- 各effectでCommandBufferを作って送信する: 演算と送信を対応付けやすいが、blurや合成を同じ親graphで最適化できず、GPU寿命管理を重複する。宣言と送信を分ける。
- 準備済みRenderGraphをframe間で再利用する: 再解析を避けられるが、graph-local画像と一回記録の所有契約に反する。共有するのはCPU定義だけとする。

## 結果と影響

利用者は固定の画像演算を一度解析して再利用でき、既存のAppend入口も共通の依存実行を使う。ImageEffectsから共通Pipelinesへの参照が増えるが、共通Pipelines側はGraphicsへ依存しない。

受入条件は共有nodeの一回配送、順序付き複数入力、generator、領域とsemantic変換、独立した再利用、過大定義の事前拒否、途中失敗の後続抑止と回収再試行、既存RenderGraphのpass・pixel契約維持である。managed検証だけをGPU画素一致や実deviceでの完了証拠とは扱わない。

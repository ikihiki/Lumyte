# ADR-GRAPHICS-0073: 2Dの準備と描画を型付きパイプラインへ統合する

- 状態: 採用
- 日付: 2026-12-04
- 基準コミット: `ebbae542bdffd077b2844b00e21f8e636595ce6f`
- 変更関係: 一部変更
- 変更元: [GRAPHICS-0022の準備と実行](GRAPHICS-0022-2d-render-graph-layers.md#記録準備実行の三段階)
- 変更対象: 組込み2D描画の準備、親グラフへの展開、実行ごとの資源保持
- 継続する判断: レイヤーと背景効果の合成規則、直接描画と既存拡張の接続

## 背景

2D描画の利用者は非同期で準備した資源を、描画とGPUの使用終了まで保持する。基準時点では準備と描画の呼び出しが分かれ、部品ごとの準備を同じ実行へ組み込みにくい。再利用する定義に準備済み資源を保存すると、別のフレームへ持ち越してしまう。

比較元は基準コミットの以下の実装である。

- `src/Graphics/Lumyte.Graphics.Drawing2D.RenderGraph/Drawing2DRenderGraphExtensions.cs`の`Append2D`は`RenderGraphRenderer2D.AppendAsync`を呼び、準備後に親グラフへ描画を追加する。

[GRAPHICS-0072の決定](GRAPHICS-0072-image-effect-pipelines.md#決定)に従い、資源管理と画像効果には共通のGraphicsテンプレートを使う。

## 決定

2Dの準備と描画を、共通の型付きGraphics契約を使う部品として提供する。描画内容から自身の契約を持つ入力部品を作り、実行ごとの画像とサービスを型付き入力で渡す。利用者は同じ実行の中で非同期準備から同期描画へ接続できる。

本ADRは共通の型付きGraphics契約を前提とし、その2Dへの適用を定める。`Stage`、`StageAsync`、`SubPipeline`、自身の契約を持つ入力部品、資源の出所とアクセスの検査は共通機構を使う。入力取得、カリング、準備と記録、キャンセル、所有権とGPU使用終了までの保持も共通契約に従い、ここでは再定義しない。

### 利用者の変更前・変更後

変更前は`Append2D`で準備を終えてから描画を記録する。以下は基準時点のAPIで、レンダラーと親グラフの生成を省略している。

```csharp
using PreparedDrawingPasses2D prepared = await parent.Append2D(renderer);
using CompiledGraphicsPipeline plan = parent.Compile();
plan.Record(commands);
// 呼び出し側がFinish、Submit、GPU完了待ちを行う。
// commands、plan、preparedの順に解放する。
```

変更後の以下のコードは本ADRで定める提案APIである。2Dの定義は入力未束縛の型付きテンプレートとし、具体的な取込みを一回分だけ保持するRenderGraphの束縛テンプレートには変換しない。

`Compile`へ元のDrawListを渡し、凍結された契約に従う型付きのフレーム入力を通常の`Invoke`へ渡す。入力画像を使わない正常終了例とし、描画リスト、デバイス、描画先とその初期状態の生成は省略する。

```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;

using var drawing = DrawingPipelineTemplate2D.Compile(list,
    targetInfo, device.Caps);
using var resources = new DrawingPipelineResources2D(device);
var frame = new DrawingFrameInput2D(
    new DrawingTextureInput2D(targetTexture, initialState, initialScope),
    [], resources, effectShaders: null);
using var parent = new GraphicsPipelineBuilder(device);
parent.Invoke(drawing.Template, frame);
using CompiledGraphicsPipeline plan = parent.Compile();
using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
await plan.RecordAsync(commands, cancellationToken);
commands.Finish();
using IGraphicsSubmission submission = device.Queue.Submit([commands]);
await submission.WaitAsync();
// 実完了後、submission、commands、plan、parent、resources、drawingの順に解放する。
// targetTextureの外側の所有者も実完了まで保持する。
```

`RecordAsync`による同じ実行の準備と記録を利用する。2D専用の実行器や、実行時に資源を追加登録する表は設けない。

### 描画内容を固定し、実行ごとの画像を渡す

`DrawingPipelineTemplate2D.Compile`は描画配列と静的な資源スキーマをコピーする。元のDrawList、画像ビュー、ネイティブ所有者、準備コンテキストは再利用する定義に保存しない。`DrawingPipelineResources2D`とnullableな`EffectShaders`は型付きフレーム入力へ含める。

`DrawingFrameInput2D`は入力画像のリストをコピーするが、画像とサービスのネイティブ所有権は借用のままとする。リストのコピーをGPU内容やネイティブ資源の複製とは扱わない。

画像の順序は`inputDiscovered`で呼び出し側へ通知する。以下は入力画像を使う例で、ビューの外側の所有者と今回の画像を対応付ける処理は省略する。

```csharp
var views = new List<IGraphicsTextureView>();
using var drawing = DrawingPipelineTemplate2D.Compile(list, targetInfo,
    device.Caps, inputDiscovered: (_, view) => views.Add(view));
var frame = new DrawingFrameInput2D(targetInput,
    frameImages, resources, effectShaders: null);
parent.Invoke(drawing.Template, frame);
// frameImagesは通知と同じ順序のDrawingTextureInput2Dのリストである。
```

組込み契約は画像の数を固定し、各要素に有限個の資源フィールドを割り当てる。`Invoke`では通知と同じ数と順序の入力を渡す。数の不一致は準備前に拒否し、各画像の実体と初期状態の検査には共通の入力契約を使う。

描画内容や資源スキーマを変える場合は再コンパイルする。同じテンプレートを別のフレームで再利用する場合は、そのフレームの画像とサービスを渡す。借用した画像とサービスの所有者はGPUの使用終了まで保持する。

### 2Dの部品を接続する

2Dの部品は共通の`GraphicsValue<T>`とファクトリーで接続する。部品ごとに描画内容に対応する資源のスキーマを確定する。

以下は入力画像を使わない2D部品の構成例である。`DrawingStages.InputStage`はDrawListを構築中だけ借用し、配列をコピーして自身の型付き契約を持つ入力部品を作る。独立した解析オブジェクトや、その寿命を管理するAPIは設けない。

```csharp
var pipeline = new GraphicsPipelineTemplateBuilder();
var inputStage = DrawingStages.InputStage(list, targetInfo, device.Caps);
var input = pipeline.Input(inputStage);
var target = DrawingStages.Target(input);
var prepared = pipeline.SubPipeline("prepare", input, child =>
{
    var geometry = child.Stage("geometry", child.Input,
        DrawingStages.BuildGeometry);
    var referenced = child.Stage("references", geometry,
        DrawingStages.ResolveReferences);
    return child.StageAsync("upload-data", referenced,
        DrawingStages.PrepareUploadAsync);
});
var output = pipeline.SubPipeline("record", prepared, child =>
{
    var transferred = child.Stage("transfer", child.Input, DrawingStages.Transfer);
    return child.Stage("draw", transferred, DrawingStages.Draw2D(target));
});
using var template = pipeline.Compile<DrawingFrameInput2D, DrawOutput>(output);
// parent.Invoke(template, frame)へDrawingFrameInput2Dを渡す。
```

`Input(inputStage)`は2Dの入力部品を登録し、その契約から論理的な入力辺を作る。`DrawingStages.Target`は公開された`GraphicsValue<DrawInput>.Shape`を照合し、組込みの描画先フィールドだけを`Resource`で投影する。実体は返さず、別スキーマの入力は拒否する。コピーした描画内容は入力部品の契約に属する不変のCPUデータとし、今回の資源と新しい部品状態は入力の投影から得る。

`BuildGeometry`などは裸のデリゲートではなく、入力スキーマから閉じた部品定義を作るファクトリーである。構築時に一度だけ実行し、メタデータを確定する。`Draw2D(target)`は出力の出所に`GraphicsResourceSource.Logical(target)`を宣言し、描画先の依存を持つ同期記録部品を返す。

`DrawInput`、`GeometryDraw`、`ReferencedDraw`、`PreparedDraw`、`TransferredDraw`は今回の入力と部品データを表す。図形、塗り、クリップ、画像、マスク、転送データの各部品を同じ方式で分ける。準備済みのネイティブ所有者を再利用する定義へ閉じ込めない。

### 参照確定から転送と描画へ接続する

2Dの資源サービスと外部シェーダーは、入力契約のCPUフィールドとして論理入力へ借用する。描画内容を表す不変データだけを定義へ保存し、実際の所有者は今回の入力から受け取る。サービスを通じて共通の資源宣言を迂回しない。

コンパイル結果は以下の境界を持つ。

```text
DrawListから静的な資源スキーマと部品の接続を固定
  → 型付きGraphicsPipelineTemplateを通常のInvokeへ渡す
  → 全挿入のメタデータを展開し、最終カリングと同期を決定
  → CompiledPipelinePlan<RecordingEnvironment>
      ├─ 準備の子境界
      │    必要な宣言資源を確保 → 図形、塗り、クリップの準備
      │    → 固定シェーダー参照の確定 → 非同期の転送データ作成
      └─ 描画の子境界
           Transferのコピー命令 → Draw2Dの順序付き描画命令
           → 出力の同期命令
```

後続の描画は準備の成功と子境界の完了を両方必要とする。準備と記録の能力の分離、失敗時の開始抑止、開始済み処理の終了管理には共通の実行契約を使う。

固定シェーダー参照は`ResolveReferences`の型付き出力へ含める。`PrepareUploadAsync`は`ReferencedDraw`を入力に要求するため、参照確定が成功するまでパッキングを始めない。参照確定の部品には資源とABIのメタデータがあり、実行中に宣言を増やさない。

`PrepareUploadAsync`は転送元のUploadメモリへHostWriteするCPU部品であり、転送先のGPUデータを初期化したことにはしない。`Transfer`は`PreparedDraw`を受ける同期記録部品とし、転送元のCopyReadと転送先のCopyWriteを宣言してコピーする。`Draw2D`はその`TransferredDraw`を受け、転送先のShaderReadを宣言する。

固定参照を確定しても、その参照先のGPU内容が初期化されたとは扱わない。転送先の生産者は`Transfer`であり、参照の取得やホスト上のパッキングで代用しない。準備と転送を一つの不透明な記録コールバックへ戻さず、共通の静的な読取り検査と依存へ接続する。

先の部品例では`geometry`を直接`PrepareUploadAsync`へ渡せず、`PreparedDraw`を直接`Draw2D`へ渡すこともできない。型と接続の検査で順序を固定するので、後から順序フラグを指定する必要はない。ネイティブのシェーダー、固定参照とバッチは今回の環境で生成し、再利用する定義へ戻さない。

出力の一時画像を次の`Draw2D`の描画先に使う場合も、共通の論理資源の投影で接続する。GPUの画素をCPUの準備結果として読み出す操作にはしない。

### レイヤーと背景効果を合成する

レイヤーは親のクリップを合成時へ遅らせ、効果の後に全体の不透明度を適用する。背景効果は直前の有限な描画先を取得し、元の背景と効果の結果を被覆率で置換する。塗りとクリップを同じ標本位置で評価し、乗算済みアルファと描画順を保つ。

レイヤーの効果には`PipelineEffects`で実際の`ImageEffectPipeline`を渡す。効果も同じ資源スキーマと部品依存へ展開し、背景の取得、効果、合成の順序を維持する。以下は記録済みレイヤーから直接コンパイルする例で、記録と入力画像の作成は省略している。

```csharp
using var layered = DrawingPipelineTemplate2D.Compile(layeredList,
    targetInfo, device.Caps);
var frame = new DrawingFrameInput2D(targetInput,
    frameImages, resources, effectShaders: null);
parent.Invoke(layered.Template, frame);
```

`EffectShaders`はフレーム入力のnullableなフィールドであり、nullなら組込み版を使う。コンストラクターで値を渡すことと、nullを選ぶことを区別する。旧来の引数表へ登録する操作は不要であり、外部の`ImageEffectShaders`を渡す場合はその所有者もGPUの使用終了まで保持する。

任意の親グラフを変更する旧`Effects`コールバックと外部の描画方式は、互換経路に残す。テンプレート用のレイヤーに`Effects`を指定すると、宣言を変更する前に拒否する。`Effects`と`PipelineEffects`は同時に指定しない。

`Lumyte.Graphics.Drawing2D.RenderGraph`名前空間と直接Rendererの経路は保持する。ResourceManager参照も互換経路で扱い、未知の拡張を自動で再利用可能にする契約にはしない。

### 公開APIの差分

以下は基準コミットとの差分であり、変更後は本ADRで定める提案APIである。共通Graphics型は前提の型として使い、その宣言は重複して掲載しない。部品データの非公開メンバーは省略する。

2D側も同じ契約と型付き入力を使う。入力部品と接続をまとめて作る利用者は直接`Compile`を使い、部品作者は`InputStage`と`Declare`を使う。テンプレートは部品と各部品の契約、接続を集約し、全体用の`Contract`は持たない。

```diff
 namespace Lumyte.Graphics.Drawing2D.RenderGraph
 {
+    // これは今回借用するデータであり、可変の資源表ではない。
+    public readonly record struct DrawingTextureInput2D(IGraphicsTexture Texture,
+        TextureState InitialState, BarrierScope InitialScope);
+    public sealed record DrawingFrameInput2D
+    {
+        public DrawingFrameInput2D(DrawingTextureInput2D target,
+            IReadOnlyList<DrawingTextureInput2D> textures,
+            DrawingPipelineResources2D resources, ImageEffectShaders? effectShaders = null);
+        public DrawingTextureInput2D Target { get; }
+        public IReadOnlyList<DrawingTextureInput2D> Textures { get; }
+        public DrawingPipelineResources2D Resources { get; }
+        public ImageEffectShaders? EffectShaders { get; }
+    }
+    public sealed class DrawingPipelineTemplate2D : IDisposable
+    {
+        public static DrawingPipelineTemplate2D Compile(DrawList2D list,
+            DrawingTargetInfo2D target, DeviceCaps capabilities,
+            CancellationToken cancellationToken = default,
+            Action<int, IGraphicsTextureView>? inputDiscovered = null);
+        public static DrawingPipelineTemplate2D Compile(RenderGraphDrawList2D list,
+            DrawingTargetInfo2D target, DeviceCaps capabilities,
+            CancellationToken cancellationToken = default,
+            Action<int, IGraphicsTextureView>? inputDiscovered = null);
+        // 元のリストはInputStageへ渡す。ここではその入力から部品を接続する。
+        public static GraphicsValue<DrawOutput> Declare(GraphicsPipelineTemplateBuilder builder,
+            GraphicsValue<DrawInput> input);
+        public GraphicsInputStage<DrawingFrameInput2D, DrawInput> InputStage { get; }
+        public GraphicsPipelineTemplate<DrawingFrameInput2D, DrawOutput> Template { get; }
+        public void Dispose();
+    }
+    // 今回の論理入力と部品データ。ネイティブ所有者を公開するgetterは持たない。
+    public sealed class DrawInput { /* 公開コンストラクターはない。 */ }
+    public sealed class GeometryDraw { /* 公開コンストラクターはない。 */ }
+    public sealed class ReferencedDraw { /* 公開コンストラクターはない。 */ }
+    public sealed class PreparedDraw { /* 公開コンストラクターはない。 */ }
+    public sealed class TransferredDraw { /* 公開コンストラクターはない。 */ }
+    public sealed class DrawOutput { /* 公開コンストラクターはない。 */ }
+    public static class DrawingStages
+    {
+        // 配列をコピーし、画像の順序はコンパイル中だけ通知する。
+        // 戻り値は自身の不変な契約を持つ入力部品とし、解析専用型は追加しない。
+        public static GraphicsInputStage<DrawingFrameInput2D, DrawInput> InputStage(
+            DrawList2D list, DrawingTargetInfo2D target, DeviceCaps capabilities,
+            CancellationToken cancellationToken = default,
+            Action<int, IGraphicsTextureView>? inputDiscovered = null);
+        public static GraphicsInputStage<DrawingFrameInput2D, DrawInput> InputStage(
+            RenderGraphDrawList2D list, DrawingTargetInfo2D target, DeviceCaps capabilities,
+            CancellationToken cancellationToken = default,
+            Action<int, IGraphicsTextureView>? inputDiscovered = null);
+        public static GraphicsResourceValue<IGraphicsTexture> Target(GraphicsValue<DrawInput> input);
+        public static GraphicsCpuStageFactory<DrawInput, GeometryDraw> BuildGeometry { get; }
+        public static GraphicsCpuStageFactory<GeometryDraw, ReferencedDraw> ResolveReferences { get; }
+        public static GraphicsAsyncCpuStageFactory<ReferencedDraw, PreparedDraw> PrepareUploadAsync { get; }
+        public static GraphicsRecordingStageFactory<PreparedDraw, TransferredDraw> Transfer { get; }
+        public static GraphicsRecordingStageFactory<TransferredDraw, DrawOutput> Draw2D(GraphicsResourceValue<IGraphicsTexture> target);
+    }
+    public sealed class DrawingPipelineResources2D : IDisposable
+    {
+        public DrawingPipelineResources2D(IGraphicDevice device);
+        public void Dispose();
+    }
     public sealed record LayerOptions2D
     {
+        public ImageEffectPipeline? PipelineEffects { get; init; }
     }
     public sealed record BackdropEffectOptions2D
     {
+        public ImageEffectPipeline? PipelineEffects { get; init; }
     }
 }
```

## 検討した代替案

2Dの準備を共通の実行へ組み込む方法を比較した。

- **レンダラー全体を一つの非同期処理で包む案**: 接続は少なく済むが、図形、参照確定、転送データ作成の差し替えと依存が隠れる。
- **準備済み資源を定義へ保存する案**: 既存の準備を使えるが、別のフレームの画像と所有者を持ち越してしまう。
- **準備を実行の外で終える案**: 既存APIに近いが、2Dの準備と描画を同じ実行の終了管理へ組み込めない。

2Dの各部品を共通の型付き接続へ展開する方法を採用する。描画内容を固定し、実行ごとの資源はフレーム入力で受け取る。

## 結果と影響

利用者は2D描画と画像効果を同じGraphicsテンプレートへ接続できる。部品作者は図形、参照確定、転送データ作成と描画を接続し、共通のカリングと同期の対象にする。

追加責務と互換性への影響は以下のとおりである。

- 描画内容や資源の構造を変える場合は再コンパイルする。
- 実行ごとの画像、描画先、シェーダーと所有者を、凍結した契約に従う型付き入力で渡す。
- 通知された画像の数と順序を保持し、GPU使用終了まで画像とサービスの所有者を保持する。
- 任意の旧コールバックと、静的スキーマを提供しないカスタム方式は互換経路で使う。

受け入れ条件として、描画配列のコピー、画像通知と入力フィールドの対応、画像数の不一致の拒否、複数フレームの資源分離を確認する。

`ResolveReferences`、`PrepareUploadAsync`、`Transfer`、`Draw2D`の型付き順序を検証する。準備が失敗した場合に転送と描画を始めず、転送先の初期化は明示したCopyWriteの生産者だけで成立することを確認する。転送を省いたGPU側の読取りは最終コンパイルで拒否し、参照確定だけで検査を通過させない。不要な2D出力の準備が共通のカリングで抑止されることも確認する。

レイヤーと背景効果は、直接描画との比較と独立した期待画素で検証する。クリップ、乗算済みアルファ、不透明度と描画順を含め、`PipelineEffects`と組込みシェーダーの選択を確認する。直接Renderer、ResourceManager参照と旧`Effects`の互換経路も検証する。

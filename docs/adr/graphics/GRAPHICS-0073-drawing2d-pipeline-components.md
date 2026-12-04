# ADR-GRAPHICS-0073: 2Dの準備と描画を型付きパイプラインへ統合する

- 状態: 採用
- 日付: 2026-12-04
- 基準コミット: `ebbae542bdffd077b2844b00e21f8e636595ce6f`

## 背景

2D描画では、非同期のbatch準備が資源と描画pageを確定し、その後に親graphへ命令を追加していた。利用者は準備ownerを別途保持する必要があり、そのままでは再利用するGraphicsテンプレートに実行ごとの資源を閉じ込めてしまう。

基準時点の`src/Graphics/Lumyte.Graphics.Drawing2D.RenderGraph/RenderGraphRenderer2D.cs`の`AppendAsync`と、`src/Graphics/Lumyte.Graphics.Pipelines/GraphicsPipelineTemplateBuilder.cs`の宣言方式を比較元とする。[画像エフェクトのテンプレート化](GRAPHICS-0072-image-effect-pipelines.md)の共通資源管理を使う。

## 決定

2Dの組込み描画をDrawListから直接Graphics専用テンプレートへコンパイルし、実行ごとに非同期準備と同期描画を行う。利用者が解析用の中間オブジェクトを作成・保持する段階は設けない。準備と描画は同じ型付きEnvironmentを使うcompiled runの子境界で実行し、利用者が別の準備処理を先に完了させる構成にはしない。

### 利用者の変更前・変更後

変更前は、準備済みownerを受け取り、記録とGPU完了を越えて保持する。`parent`は基準時点の`GraphicsPipelineBuilder`、`renderer`は既に設定された`RenderGraphRenderer2D`である。

```csharp
using PreparedDrawingPasses2D prepared = await parent.Append2D(renderer);
using CompiledGraphicsPipeline plan = parent.Compile();
plan.Record(commands);
// Finish、Submit、完了待ちの後にcommands、plan、preparedを解放する。
```

変更後は、組込みCanvasのCPU記録を直接コンパイルし、同じ定義を明示的なフレーム入力へ展開する。以下は今回追加するAPIの利用例であり、device、list、description、commandsの取得とGPU完了待ちは省略している。

```csharp
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;

using var drawing = DrawingPipelineTemplate2D.Compile(list,
    new DrawingTargetInfo2D { Description = description }, device.Caps);
using var resources = new DrawingPipelineResources2D(device);
using var parent = new GraphicsPipelineBuilder(device);
var target = parent.CreateTexture(description);
parent.Invoke(drawing.Template,
    new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture>
    {
        [drawing.Target] = target,
    },
    new GraphicsTemplateArguments().Set(drawing.Resources, resources));
parent.MarkOutput(target);
using CompiledGraphicsPipeline plan = parent.Compile();
await plan.RecordAsync(commands, cancellationToken);
// 呼出元がFinish、Submit、実完了待ちを行う。
// 入力画像がある場合はdrawing.Texturesにも今回のgraphのhandleを渡す。
```

`Description`はコンパイル時と挿入時で一致させる。例のLoadは初期化済みtargetを必要とし、新規targetならコンパイル引数の`LoadOp`を`AttachmentLoadOp.Clear`にする。生成された定義は元DrawListやnative viewを保持しない。画像を含む記録ではコンパイル中の`inputDiscovered`でslot対応を受け取り、各実行で対応する画像を明示的にbindする。

### コンポーネント作者の組立

`GraphicsPreparationPipelineBuilder<TInput>`で準備部品を記述する。型付き値の所属を検査し、Stageは定義順に実行する。子定義は`SubPipeline`で接続し、使い捨ての実行状態を定義に保存しない。

```csharp
using Lumyte.Graphics.Pipelines;

var child = new GraphicsPreparationPipelineBuilder<int>();
var shifted = child.Stage("offset", child.Input, (_, value) => value + 1);
var offset = child.Compile(shifted);
var author = new GraphicsPreparationPipelineBuilder<int>();
var nested = author.SubPipeline("prepare-child", author.Input, offset);
var ready = author.StageAsync("prepare-async", nested,
    async (_, value, token) =>
    {
        await Task.Yield();
        token.ThrowIfCancellationRequested();
        return value * 2;
    });
var payload = author.Stage("payload", ready, (_, value) => new PreparedComponent(value));
var preparation = author.Compile(payload);
var graphics = new GraphicsPipelineTemplateBuilder();
var input = graphics.Parameter<int>();
graphics.AddPass("draw-component", preparation, input,
    (context, value) =>
    {
        // contextで宣言済み資源を解決し、valueを使って同期記録する。
    }).KeepAlive();
using var template = graphics.Compile();

sealed record PreparedComponent(int Value) : IDisposable
{
    public void Dispose() { }
}
```

AddPassへ渡す最終payloadはclassかつIDisposableとし、実行ownerが退役まで保持する。中間の型付き値は値型でもよい。実際のGPU用途では、このpassにread/writeとstate/scopeを宣言する。`KeepAlive`は宣言で表せない副作用のrootであり、宣言不足を補わない。複数部品の2D宣言は`DrawingPipelineTemplate2D.Declare`で、effect宣言は`ImageEffectPipeline.Declare`で同じGraphicsテンプレートへ接続できる。

組込みのpageはgeometry record、paint、clip、image、mask、metadata、数値streamの型付き準備Stageと、native資源の子パイプライン、upload pass、draw passで構成する。Compile内部でschemaとpageを固定した後、実行時に今回のGPU参照をpayloadへ解決する。任意の外部strategyの内部アルゴリズムまで自動で解析する契約ではない。

### コンパイル後の構造

```text
Canvas/DrawListまたはlayer記録
  → 内部コンパイル（geometry・paint・clip・資源schemaをsnapshot）
  → GraphicsPipelineTemplate（資源・pass・use・依存・出力）
  → Invoke（今回のtarget・画像・native ownerをbind）
  → 全体Compile（カリング・hazard・barrier）
  → CompiledPipelinePlan<RecordingEnvironment>
      ├─ preparation境界
      │    allocation → native準備 → 固定参照materialize
      │    → typed preparation子境界 → 非同期payload packing
      └─ drawing境界（準備成功後）
           upload → 順序付き同期draw → export barrier
```

Environmentは実行ごとに作る。子境界は同じroot内の完了能力を持ち、準備の実完了後にのみ描画へ進む。共通の中立planが依存・終端・drainを管理し、別schedulerやThreadPoolへの追加dispatchは作らない。同期記録はcommand bufferへ命令を書く処理であり、GPU完了そのものではない。

`RecordAsync`はcommand bufferのFinishやSubmitを行わない。描画境界もExecutionのCommand投入を意味せず、呼出元が渡した記録先を使う。完了hookは同期・非blockingであり、GPU fence待ちを埋め込まない。

### 資源・取消・失敗

- カリング後のlive passだけを準備する。未使用の組込み描画はshader生成、upload、一時allocationも行わない。
- shader参照をmaterializeしてから、それに依存するpayloadをpackする。準備contextは有効scopeとdeclared資源だけを解決し、外へ保存しない。
- disposableなStage出力は直ちに実行ownerへ移す。部分構築は`context.Own`で保持し、後続の失敗でも回収台帳から落とさない。
- 取消は未開始処理を抑止し、開始済み処理をdrainする。FaultedなOperationCanceledExceptionは型だけで取消へ変換しない。
- 準備中のplan・instanceの解放を拒否する。記録失敗時はcommandsを破棄してからplanを解放し、解放失敗entryは再試行できる。
- GPU送信後は実完了またはbackendの退役確認までplanと入力を保持する。待機取消はGPU完了ではない。
- topology、描画データ、対象geometry、資源schemaを変える場合は再コンパイルする。フレームのnative handle差替えと定義の構造変更を混同しない。

### layer・backdropと互換経路

layerは親clipを後段へ遅延し、effect後のgroup opacityと相関した合成を保つ。backdropは直前の有限targetをsnapshotし、元背景と効果結果を既存のcoverageで置換する。paintとclipを同じsample位置で評価し、既存のpremultiplied alphaと描画順を変えない。

layer記録のCompile overloadはeffect用parameterを必ず宣言する。組込みshaderを使う場合も、nullable parameterを省略せずnullとしてbindする。既に記録した`layeredList`を使う例を示す。

```csharp
using var layered = DrawingPipelineTemplate2D.Compile(layeredList,
    targetInfo, device.Caps);
var arguments = new GraphicsTemplateArguments()
    .Set(layered.Resources, resources)
    .Set(layered.EffectShaders!, null);
parent.Invoke(layered.Template,
    new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture>
    {
        [layered.Target] = target,
    }, arguments);
```

画像がある場合はこのdictionaryにも全Textures slotをbindする。nullの代わりに外部`ImageEffectShaders`を渡す場合、そのownerもGPU退役まで保持する。

新しい定義では`LayerOptions2D.PipelineEffects`と`BackdropEffectOptions2D.PipelineEffects`へ`ImageEffectPipeline`を渡す。任意のgraphを変更する既存`Effects` callbackはtemplate modeでは宣言前に拒否し、旧adapter経路に残す。両指定を同時に使わない。custom strategyや明示的な既存ResourceManager参照も旧adapterとして区別する。

`Lumyte.Graphics.Drawing2D.RenderGraph`名前空間は保持する。通常Canvasの記録APIと直接Rendererの経路を削除せず、新しい部品は型付き準備とsymbolic Declareで構築する。

### 公開APIの差分

```diff
 namespace Lumyte.Graphics.Drawing2D.RenderGraph
 {
+    public sealed partial class DrawingPipelineTemplate2D : IDisposable
+    {
+        // 元listはコンパイル中だけ借用し、定義には必要なstreamだけをsnapshotする。
+        public static DrawingPipelineTemplate2D Compile(DrawList2D list,
+            DrawingTargetInfo2D target, DeviceCaps capabilities,
+            CancellationToken cancellationToken = default,
+            Action<int, IGraphicsTextureView>? inputDiscovered = null);
+        // 部品作者も中間解析型を受け取らず、listから同じ定義へ直接宣言する。
+        public static void Declare(GraphicsPipelineTemplateBuilder builder,
+            DrawList2D list, DrawingTargetInfo2D geometry,
+            GraphicsTemplateTexture target,
+            IReadOnlyList<GraphicsTemplateTexture> sampled,
+            GraphicsTemplateParameter<DrawingPipelineResources2D> resources,
+            DeviceCaps capabilities, CancellationToken cancellationToken = default,
+            Action<int, IGraphicsTextureView>? inputDiscovered = null);
+        public GraphicsPipelineTemplate Template { get; }
+        public GraphicsTemplateTexture Target { get; }
+        public IReadOnlyList<GraphicsTemplateTexture> Textures { get; }
+        public GraphicsTemplateParameter<DrawingPipelineResources2D> Resources { get; }
+        public GraphicsTemplateParameter<ImageEffectShaders?>? EffectShaders { get; }
+        public void Dispose();
+    }
+    public sealed class DrawingPipelineResources2D : IDisposable
+    {
+        public DrawingPipelineResources2D(IGraphicDevice device);
+        public void Dispose();
+    }
 }
 namespace Lumyte.Graphics.Pipelines
 {
     public sealed partial class CompiledGraphicsPipeline
     {
+        // 非同期準備と同期記録を同一runで行う。Finish/Submitは呼出元が所有する。
+        public ValueTask RecordAsync(IGraphicsCommandBuffer commands,
+            CancellationToken cancellationToken = default);
     }
 }
```

型付き準備の主要宣言も今回の追加である。

```diff
 namespace Lumyte.Graphics.Pipelines
 {
+    public sealed class GraphicsPipelineTemplateBuilder
+    {
+        // 最終payloadは実行ごとに所有し、退役時に解放する。
+        public GraphicsTemplatePass AddPass<TInput, TPayload>(string name,
+            GraphicsPreparationPipeline<TInput, TPayload> pipeline,
+            GraphicsTemplateParameter<TInput> input,
+            Action<GraphicsTemplateContext, TPayload> record)
+            where TPayload : class, IDisposable;
+    }
+    public sealed class GraphicsPreparationPipelineBuilder<TInput>
+    {
+        public GraphicsPreparationValue<TInput> Input { get; }
+        public GraphicsPreparationValue<TResult> Stage<T, TResult>(string name,
+            GraphicsPreparationValue<T> input,
+            Func<GraphicsTemplatePreparationContext, T, TResult> operation);
+        public GraphicsPreparationValue<TResult> StageAsync<T, TResult>(string name,
+            GraphicsPreparationValue<T> input,
+            Func<GraphicsTemplatePreparationContext, T, CancellationToken,
+                ValueTask<TResult>> operation);
+        public GraphicsPreparationValue<TResult> SubPipeline<T, TResult>(string name,
+            GraphicsPreparationValue<T> input,
+            GraphicsPreparationPipeline<T, TResult> pipeline);
+        public GraphicsPreparationPipeline<TInput, TOutput> Compile<TOutput>(
+            GraphicsPreparationValue<TOutput> output);
+    }
 }
```

`GraphicsPreparationPipelineBuilder<TInput>`のStage、StageAsync、SubPipeline、Compileは上記の作者例の型付き値を受け取る。準備pipelineを受ける`GraphicsPipelineTemplateBuilder.AddPass`は型付き入力parameterと同期record callbackを結び、`PrepareAfterShaderReferences`は固定参照を使うpackingの段階を選ぶ。既存の同期`Record`は同期定義用に残し、非同期定義の誤用はplanを消費する前に拒否する。

## 検討した代替案

全Rendererを一つの非同期Stageで包む案は、部品の差替えと準備・描画の境界が見えなくなるため採用しない。旧batchを先に準備してテンプレートへcaptureする案も、再利用と資源寿命を混同する。

非同期準備をgraphの外で完了させる案は既存APIに近いが、利用者が求める同一runの取消・drain・境界管理に統合できない。GPU側の新schedulerを作る案は、中立planと既存のcommand/queueを重複させる。

## 結果と影響

利用者は2Dとeffectを同じGraphicsテンプレートで合成でき、部品の準備を型付きStageと子定義で記述できる。カリングと資源依存は展開後にまとめて処理する。定義のschemaを変更するときの再コンパイルと、GPU完了までの寿命管理は利用者に残る。

検証では、複数frameのfresh資源、未使用passの準備抑止、固定参照とpackingの順序、取消drain、元例外保持、部分失敗と再回収、layer/backdropの独立画素oracleを確認する。通常の直接描画との比較に加え、外部assemblyの公開API経路とstrict NativeAOTでも実送信・読戻しを検証する。

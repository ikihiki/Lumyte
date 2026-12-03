# ADR-GRAPHICS-0072: 画像エフェクトと資源管理を共通パイプライン基盤へ移す

- 状態: 採用
- 日付: 2026-12-04
- 基準コミット: `00bb8d4d5cd43d403d1271db43fc7d9a9378c4d2`
- 変更関係: 一部変更
- 変更元: [GRAPHICS-0017](GRAPHICS-0017-image-effects.md)の「定義とRenderGraphへの変換」と[GRAPHICS-0015](GRAPHICS-0015-render-graph.md)の資源・pass管理
- 変更対象: effectの解析・配送、共通GPU計画管理の所有assemblyと公開型
- 継続する判断: linear premultiplied画像、領域・shaderの意味、同一計画内の資源、明示的なRecord・Submit・GPU完了後の回収

## 背景

画像エフェクトをパイプラインで扱う利用者は、RenderGraphを作らずに資源とpassを宣言・記録したい。基準実装ではImageEffectDefinitionのAppendPasses、EffectImageのtexture、準備contextの寿命、shader bindingと一時allocationがRenderGraphの型・assemblyへ結び付いている。

基準ソースは`src/Graphics/Lumyte.Graphics.ImageEffects`と`src/Graphics/Lumyte.Graphics.RenderGraph`である。RenderGraphの別名をinterface越しに呼ぶだけでは、管理の依存方向や所有者は変わらない。

## 決定

資源・pass・準備・記録・寿命の実装をLumyte.Graphics.Pipelinesへ移し、ImageEffectsはその共通基盤だけへ依存する。RenderGraphは同じGraphicsPipelineBuilderを継承する上位入口とし、二つ目の管理engineを持たせない。画像演算の固定依存は共通PipelineTemplateへ解析し、AppendごとのCompiledPipelinePlanと型付きEnvironmentで配送する。

### 利用者の変更前・変更後

次は同じ入力画像へeffectを適用する抜粋であり、device・description・source画像の初期化とGPU完了までの所有は呼出側が行う。

変更前の基準API:

```csharp
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.RenderGraph;

using var graph = new RenderGraph(device);
RenderGraphTexture texture = graph.CreateTexture(description);
var source = new EffectImage(texture, bounds, EffectColorSemantic.SceneLinear);
EffectImage output = graph.AppendOpacity(source, 0.5f);
graph.MarkOutput(output.Texture);
using CompiledRenderGraph plan = graph.Compile();
```

変更後はRenderGraphの参照が不要になる。

```csharp
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;

using var graph = new GraphicsPipelineBuilder(device);
GraphicsPipelineTexture texture = graph.CreateTexture(description);
var source = new EffectImage(texture, bounds, EffectColorSemantic.SceneLinear);
var effects = ImageEffectGraph.Create(new OpacityEffect(0.5f), ImageEffectGraph.Source());
ImageEffectPipeline pipeline = effects.Compile();
EffectImage output = graph.AppendEffectPipeline(pipeline, source);
graph.MarkOutput(output.Texture);
using CompiledGraphicsPipeline plan = graph.Compile();
```

この抜粋は画像への初期書込みを示していない。実際にはeffectのreadより前にclear/upload等のwriterを宣言する。Record後のFinish・Queue.Submit・Waitと、GPU使用終了後のDisposeは呼出側が行う。共通builderのCompileやeffectのAppendはSubmitやGPU完了ではない。

### 管理本体の移設と依存方向

```text
RenderGraph（constructor facade） ─┐
ImageEffects / Drawing2D adapter ──┼→ Graphics.Pipelines → Shared / Abstractions
Resources / Diagnostics adapter ──┘

effect定義 → 共通Core PipelineTemplate / 型付きEnvironment
          → GraphicsPipelineBuilderへ資源・pass宣言
          → CompiledGraphicsPipeline → Record → 呼出側のSubmit / Wait
```

- **単一管理**: GraphicsPipelineBuilderが資源identity、pass/use、output/export、依存順・culling、barrier、allocationを持つ。CompiledGraphicsPipelineが記録結果・一時allocation・viewと保持ownerを持つ。元の実装を移し、RenderGraph側へ同じcompilerや台帳を残さない。
- **上位入口**: RenderGraphはGraphicsPipelineBuilderを継承する。同じhandleとpassは同じidentityに属し、下位planのopaqueなRecordを上位passで再生する方式でも、native allocationの再importでもない。
- **effectの型境界**: EffectImageはGraphicsPipelineTexture、AppendPassesはGraphicsPipelineBuilder、EffectPreparationContextはIGraphicsPipelineLifetimeを使う。ImageEffectsのproject/assemblyと公開契約にRenderGraph依存を残さない。共通基盤も上位RenderGraphを参照しない。
- **移行互換性**: RenderGraphのconstructor入口は残すが、旧RenderGraphTexture・RenderGraphContext・CompiledRenderGraph・observer等の専用型は共通GraphicsPipeline型へ置換する。旧型のbinary/source互換shimを提供する変更ではない。既存consumer・拡張登録・diagnostic adapterも同じ共通型へ移行する。

### 準備・shader binding・記録・退役

- **準備順序**: live passを確定し、一時資源を確保してからIGraphicsPipelinePreparation.Prepareを呼び、全準備が終わった後に最初のcommandを記録する。GraphicsPipelinePreparationContextはlive passと宣言済みallocationの検査付きresolverだけを公開し、command bufferを公開しない。callback終了後のcontext利用を拒否する。
- **binding所有**: shader資源owner、ArgumentTablePlan、passごとのlookup、module/range/accessの登録とsampler cacheを共通基盤へ一緒に移す。上位encoderやeffectが二つ目のtableを作らない。既存IShaderArgumentsの型・metadata・通常SetArguments経路を保持し、reflectionによる再探索を足さない。
- **記録**: GraphicsPipelineContextとrender/compute encoderは同じpass宣言を検査してnative資源を解決する。Recordは一回であり、Finish/Submit/Waitを含まない。送信後の出力state/scopeはその成功planのsnapshotで、外部利用後の最新stateまで自動追跡するものではない。
- **所有**: 固定GPU資源は準備開始前からRetainしたownerへ移す。成功Compileは所有をcompiled planへ移し、元builderは二重解放しない。解放はview・一時allocationの後に保持lifetimeを処理する。解放失敗は同じownerへ保持してretryし、未完了のSubmitted commandの資源をDisposeしない。
- **診断**: 共通observerは共通run/snapshot/statistics型を使い、上位diagnostic adapterが実装する。既存EventSource名とencoder cleanup例外keyは収集側との接続を保つため維持する。共通側へ上位observer型や独立したprofiling基盤を持ち込まない。

### effect解析と各回の実行

ImageEffectGraph.Compileは固定トポロジーを一度だけ解析し、再利用可能なImageEffectPipelineを返す。解析時にAppendPassesやGPU資源生成を行わない。毎回のAppendは新しい結果slot・Environment・共通planを作り、参照identityが同じnodeを一度だけ実行する。effectの不変パラメーターとcaptureは作者が不変性・並行利用を保証する借用品である。

- Graph由来のpipelineは従来どおり一つのsourceを全Source葉へ束縛する。sourceを使わないgeneratorでもそのsemanticを引き継ぐ。Create(effect)はInputCount個の独立入力を取り、0入力ではcontextのsemanticを使う。
- 全入力の数・正の領域・semantic・所属builderとcontextのdeviceを検査してから開始し、出力も宣言したbounds・semantic・所属と一致した場合だけ公開する。入力順序とshared producerを保ち、packing用GPU passを追加しない。
- 深さ256、異なるstage4096、固定入力参照総数262144の有限上限を守る。固定参照のcopy前に計数し、過大定義はGPU準備前に拒否する。
- 処理はCPU上の同期pass宣言であり、未完了ValueTaskを同期waitしない。失敗はcontextを閉じて後続を抑止する。呼出側は部分計画をdiscardし、ownerからcleanupをretryする。GPU結果やgraph-local handleを再利用定義へ保存しない。

### 公開API差分

以下は所有assemblyと主要な型境界の差分である。GraphicsPipelineBuffer等の共通handle、descriptor、encoder、preparation、observerは従来のRenderGraph接頭辞の契約を同じ責務で置換する。

```diff
+namespace Lumyte.Graphics.Pipelines
+{
+    public class GraphicsPipelineBuilder : IDisposable
+    {
+        public GraphicsPipelineBuilder(IGraphicDevice? device = null,
+            string name = "render-graph", IGraphicsPipelineObserver? observer = null,
+            GraphicsPipelineExtensions? extensions = null);
+        public GraphicsPipelineTexture CreateTexture(TextureDesc desc, string? name = null);
+        public CompiledGraphicsPipeline Compile(long frameId = 0,
+            GraphicsPipelineCaptureOptions? capture = null);
+    }
+    public interface IGraphicsPipelineLifetime : IDisposable { void Validate(); }
+    public interface IGraphicsPipelinePreparation : IGraphicsPipelineLifetime
+    {
+        void Prepare(GraphicsPipelinePreparationContext context);
+    }
+}
 namespace Lumyte.Graphics.RenderGraph
 {
-    public sealed class RenderGraph : IDisposable
+    public sealed class RenderGraph : GraphicsPipelineBuilder
     {
-        public CompiledRenderGraph Compile(long frameId = 0, RenderGraphCaptureOptions? capture = null);
+        // Compile等は共通builderから継承する。
     }
 }
 namespace Lumyte.Graphics.ImageEffects
 {
-    public readonly record struct EffectImage(RenderGraphTexture Texture,
+    public readonly record struct EffectImage(GraphicsPipelineTexture Texture,
         EffectPixelRect Bounds, EffectColorSemantic ColorSemantic);
     public abstract record ImageEffectDefinition
     {
-        public abstract EffectImage AppendPasses(EffectPreparationContext context,
-            RenderGraph plan, ReadOnlySpan<EffectImage> inputs);
+        public abstract EffectImage AppendPasses(EffectPreparationContext context,
+            GraphicsPipelineBuilder plan, ReadOnlySpan<EffectImage> inputs);
     }
-    public sealed class EffectPreparationContext : IRenderGraphLifetime
+    public sealed class EffectPreparationContext : IGraphicsPipelineLifetime
-    public sealed class ImageEffectsGraphContext
+    public sealed class ImageEffectsPipelineContext
-    public static class ImageEffectRenderGraphExtensions
+    public static class ImageEffectPipelineExtensions
     {
+        public static EffectImage AppendEffectPipeline(this GraphicsPipelineBuilder plan,
+            ImageEffectPipeline pipeline, params EffectImage[] inputs);
     }
+    public sealed class ImageEffectPipeline
+    {
+        public int StageCount { get; }
+        public int InputCount { get; }
+        public static ImageEffectPipeline Create(ImageEffectDefinition effect);
+    }
     public sealed class ImageEffectGraph
     {
+        public ImageEffectPipeline Compile();
     }
 }
```

ImageEffectPipelineExtensionsの既存AppendOpacity・AppendEffects等も、受け口をGraphicsPipelineBuilderへ移す。RenderGraphの派生instanceからも同じ拡張を呼べるが、独自effect作者のoverrideと旧handle型の明示宣言は移行が必要である。

## 検討した代替案

- effectの配送だけを共通planへ移す: 依存実行を再利用できるが、effectの公開型と資源所有がRenderGraphに残る。管理本体も下位へ移す。
- interface越しにRenderGraphへ委譲する: 表面の参照を隠せるが、下位だけでは記録・回収できず管理ownerは上位のままとなる。同じ実装を下位が所有する。
- 管理実装を複製する: effect単独で使えるが、shader準備・barrier・回収の意味が二系統になる。RenderGraphも共通基盤を使う。

## 結果と影響

ImageEffectsは上位RenderGraphなしで画像演算を宣言し、共通基盤だけでcompile・recordできる。旧handle/context型の明示利用者には移行が必要だが、資源identity・管理台帳・shader bindingは一つに保てる。

受入条件はeffect/common assemblyと公開契約のRenderGraph非依存、下位だけの外部consumerによる記録・送信・解析画素の読戻し、shared nodeと複数frameの独立性、preparation順序、shader metadataと宣言検査、回収retry、旧RenderGraph入口・Drawing2D・Resources・diagnostic adapterの既存動作である。managed検証とsoftware GPUの検証を実hardware/D3D12の証明と混同しない。

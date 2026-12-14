# ADR-GRAPHICS-0072: RenderGraphと画像エフェクトをGraphics専用テンプレートへ統一する

- 状態: 採用
- 日付: 2026-12-04
- 基準コミット: `00bb8d4d5cd43d403d1271db43fc7d9a9378c4d2`
- 変更関係: 一部変更
- 変更元: [GRAPHICS-0017](GRAPHICS-0017-image-effects.md)の定義と展開、[GRAPHICS-0015](GRAPHICS-0015-render-graph.md)の計画・所有
- 変更対象: Graphics専用テンプレート、RenderGraphのCompile結果、effectの宣言と入力束縛、管理の所有assembly
- 継続する判断: linear premultiplied画像、領域・shaderの意味、明示Record・Submit・GPU完了後の回収、カリングとbarrier

## 背景

画像エフェクトとRenderGraphを共通パイプラインへ接続する利用者は、処理の依存に加え、GPU資源・用途・state/scope・準備情報を再利用定義として渡したい。基準実装ではeffectがRenderGraphへ直接passを追加し、Compileは一回記録用CompiledRenderGraphを返すため、再利用するGPU定義と各回の実行状態を区別できない。

基準ソースは`src/Graphics/Lumyte.Graphics.ImageEffects`と`src/Graphics/Lumyte.Graphics.RenderGraph`、共通CoreのPipelineTemplateである。Coreの論理stage/edgeだけでは資源のread/write、画像仕様、bindingと準備の契約を表せない。

## 決定

Graphics専用のGraphicsPipelineTemplateを再利用定義の共通入口にする。RenderGraphはその作者adapterとしてCompileでテンプレートを返し、effectも画像仕様を確定して同じテンプレートへ宣言する。Invokeは一つの下位計画へ展開し、資源・pass・準備・binding・記録・寿命管理はGraphics.Pipelinesだけが所有する。

### 利用者の変更前・変更後

変更前は基準APIのRenderGraphが直接実行計画を作る。device・画像のwriter宣言とGPU完了までの所有は呼出側の既存処理とし、ここでは入口を示す。

```csharp
using var graph = new Lumyte.Graphics.RenderGraph.RenderGraph(device);
RenderGraphTexture output = graph.CreateTexture(description);
// graph.AddPass(...).UseTexture(...)でwriterと依存を宣言する。
graph.MarkOutput(output);
using CompiledRenderGraph plan = graph.Compile();
```

変更後のRenderGraphはdeviceを保持せず、GPU定義をCompileする。usingはSystem.Numerics、Lumyte.Graphics.Abstractions、Lumyte.Graphics.Pipelines、Lumyte.Graphics.RenderGraphとする。

```csharp
var author = new RenderGraph();
GraphicsTemplateTexture image = author.CreateTexture(description);
GraphicsTemplateParameter<Vector4> color = author.Parameter<Vector4>();
author.AddPass("clear", ctx =>
{
    Vector4 value = ctx.Parameter(color);
    IRenderEncoder encoder = ctx.Context.Commands.BeginRenderPass(new()
    {
        ColorAttachments = [new()
        {
            View = ctx.Context.CreateTextureView(ctx.Texture(image)),
            LoadOp = AttachmentLoadOp.Clear,
            StoreOp = AttachmentStoreOp.Store,
            ClearValue = new(value.X, value.Y, value.Z, value.W),
        }],
    });
    encoder.End();
}).UseTexture(image, TextureState.ColorAttachment,
    new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite));
author.MarkOutput(image);
using GraphicsPipelineTemplate template = author.Compile();

using var builder = new GraphicsPipelineBuilder(device);
GraphicsPipelineTemplateInstance call = builder.Invoke(template,
    arguments: new GraphicsTemplateArguments().Set(color, new Vector4(1, 0, 0, 1)));
builder.MarkOutput(call.Texture(image));
using CompiledGraphicsPipeline plan = builder.Compile();
```

descriptionは正の寸法とRenderAttachment等の必要usageを持つTextureDescとする。plan.Record、commands.Finish、Queue.Submit、Wait、GPU使用終了後のDisposeは別の呼出側処理であり、author.Compileやbuilder.Invokeは送信ではない。

専用GraphicsPipelineTemplateBuilderで同じ定義を直接作り、CompileしてInvokeへ渡すこともできる。AddRenderGraph拡張は未CompileのRenderGraphだけを受け、内部で一時Compile→通常Invoke→一時template閉鎖を行う省略記法とする。作成済みtemplateを渡す入口はInvokeだけである。

### テンプレートに保持するGraphics情報

```text
RenderGraph / GraphicsPipelineTemplateBuilder / effectの宣言
 → GraphicsPipelineTemplate（不変のGPU定義）
 → Invoke（入力束縛・identity再対応付け）
 → 共通の資源・pass IR
 → final Compile（全体の依存・カリング・barrier）
 → Prepare → Record → 呼出側のSubmit / Wait → 回収
```

- **資源**: texture/storageの型付きsymbol、descriptor、入力slot、出力projection、exportの最終state/scopeを保存する。raw bufferとIShaderArgumentsのshader-dataは別の型としてABI・count・memory目的を保持する。
- **pass**: record recipe、正確なread/writeのuse、texture view、buffer range、state/scope、discard、明示依存index、KeepAliveを保存する。samplerはnative objectではなくdescriptor recipeとする。
- **準備**: 型付きpayload factoryとrecord recipe、typed parameter identityを保持する。解析済みnative plan、元frameのallocation、prepared binding ownerやWorkContextをtemplateに保存しない。callbackの任意captureはdeep cloneせず、作者が不変性と借用寿命を守る。
- **解析**: 宣言時に容量を検査し、Compileでsnapshotと反復的なcycle検査を行う。上限は4096pass、texture/storage合計65536、4096parameter、262144use/dependencyである。CompileではGPU資源やprepared payloadを生成しない。

### コンパイル後の具体的な保持形式

GraphicsPipelineTemplateはTextures・Storage・Passes・Parameters・Outputs・Exports・StorageExportsを保持する。例えば各passの内部snapshotは次の実装形であり、Coreのstage番号とedgeだけへ情報を落とさない。これはGraphicsTemplatePass内の内部宣言で、別の公開constructorを追加する例ではない。

```csharp
internal sealed record Declaration(
    GraphicsTemplatePass Symbol,
    TextureUse[] Uses,
    int[] Dependencies,
    SamplerDesc[] Samplers,
    StorageUse[] StorageUses,
    bool KeepAlive,
    Action<GraphicsTemplateContext> Record,
    Func<GraphicsTemplatePreparationContext, IDisposable>? Prepare);
```

Usesにはtexture symbol・state・scope・discard・viewが、StorageUsesにはtyped storage symbol・offset/count・scope・discardが入る。Invokeはこの不変配列を読み、対応するinstanceのhandleとpassへ展開する。Record/Prepare recipeは展開後のscopeからsymbolを解決し、作者builderそのものを呼び直さない。

### Invoke・出力・失敗

Invokeはtexture入力の明示bindingとGraphicsTemplateArgumentsを検査・snapshotし、resource/pass/bindingを毎回freshなidentityへ対応付ける。buffer/shader-data入力はsymbol.Bindingの型付きparameterで渡す。入力のdescriptor・所属・型が違えば、実行へ渡さない。

- 二回のInvokeは別のproducerで、一つのinstanceから同じsymbolを再取得する場合だけ同じ出力を共有する。別templateのsymbolや閉鎖済みtemplateからの新規admissionを拒否する。
- templateのMarkOutputは戻り値のprojectionを宣言するだけで、各挿入を無条件なglobal rootにしない。callerが最終出力をMarkOutputする。明示Exportは外部へ観測される最終state/scopeでありglobal rootになる。
- 展開前にinstanceのcleanup ownerを保持する。途中失敗で追加分を完全に戻せない場合はbuilderをFailedSealedにし、そのownerを失わず回収可能にする。失敗後のCompile/AddPassを認めず、部分成功の計画を公開しない。
- raw AddRenderGraphは明白な閉鎖destination・入力所属・descriptor・不足parameterをCompile前に検査する。一時Compile成功によるsourceの封印は、その後のInvoke失敗では戻らない。
- template.Disposeは新規admissionを閉じるだけで、挿入済みconsumerが持つ不変定義や結果を無効化しない。native資源のDisposeはtemplateの閉鎖とは別である。

### effectも同じテンプレート経路を使う

ImageEffectGraph.Compileの結果は画像演算の粗いトポロジーであり、これだけをGPU定義とは扱わない。ImageEffectPipeline.Specializeへhost-readyなEffectImageSchemaを渡して、資源・GPU pass・use・準備情報を確定したImageEffectGraphicsTemplateを作る。そのTemplateが通常のGraphicsPipelineTemplateである。

```csharp
ImageEffectPipeline effects = ImageEffectGraph.Create(
    new OpacityEffect(0.5f), ImageEffectGraph.Source()).Compile();
using ImageEffectGraphicsTemplate specialized = effects.Specialize(
    [new(source.Bounds, source.ColorSemantic, source.Texture.Description)]);
EffectImage output = specialized.Invoke(builder, [source]);
```

- **作者API**: ImageEffectDefinition.DeclarePassesはEffectTemplateContextとGraphicsPipelineTemplateBuilder、symbolicなEffectTemplateImage入力を受け取る。旧native AppendPasses fallbackは残さない。共有nodeは一回のspecializationで一度だけ宣言する。
- **動的仕様**: bounds・semantic・descriptorはspecialization時に検査する。同じ仕様の別入力handleには同じspecialized templateを再利用できる。仕様が変われば粗いトポロジーから再specializeする。暗黙のspecialization cacheは作らない。
- **便利入口**: 既存AppendEffect/AppendEffects/AppendEffectPipelineも、内部でSpecialize→通常Invokeを通る。各呼出しでspecializeすることと、明示templateの再利用を区別する。Record時に作者callbackを再実行してトポロジーを組み立てない。
- **画像契約**: 宣言された出力の領域・semanticだけでなく、symbolのtexture descriptorの寸法・Rgba16Float・単一mip/layer・sampled用途との整合を検査する。偽のboundsを付けた別サイズ画像を親へ公開しない。
- **shader入力**: shader artifact/providerや借用native moduleはtyped parameterで各Invokeへ明示的に渡す。再利用定義の隠れたnative ownerにしない。builtinのshader/pipeline生成はlive passのPrepareでfresh ownerへ移す。
- **独自の準備**: EffectTemplateContext.Prepareは明示的なlive preparation recipeを宣言する。作者時点では実行せず、実行時は部分資源を直ちにownerへ移す。作者の宣言が失敗しただけで、まだ準備していない呼出側資源をDisposeしない。

### 管理基盤と所有の継続

Graphics.Pipelinesが一つのcompilerと資源台帳を所有する。templateはそのIRへ展開され、opaqueな子CompiledGraphicsPipelineを別passで再Recordしない。ImageEffectsはRenderGraphのassembly・公開handle/contextに依存しない。RenderGraphもruntime builderを継承するfacadeではなく、template作者adapterである。

live passの確定とallocationの後、最初のcommand前に準備を行う。GraphicsTemplatePreparationContextは宣言したlive資源とparameterだけを解決し、commandを公開しない。準備payloadや部分資源は生成直後にownerへ移し、失敗時もcleanup ledgerへ保持する。shaderのArgumentTablePlanとpass lookupはcommon ownerを共有し、宣言にない参照・range・viewを記録時に使わせない。

既存の単一queue、barrier、不要pass除去、GPU完了/command破棄後のview・allocation・lifetimeの順次回収、失敗した解放のretryを維持する。独立したschedulerや送信hostは追加しない。既存profilingのEventSource名とencoder cleanup keyは収集側との接続を保つため維持する。

### 公開API差分

主要な変更を示す。共通handle・encoder・preparation・observerはGraphicsPipeline接頭辞へ移し、旧RenderGraph型の互換shimは提供しない。rawの一回記録用consumerは下位GraphicsPipelineBuilderを直接使用する。

```diff
 namespace Lumyte.Graphics.RenderGraph
 {
     public sealed class RenderGraph
     {
-        public RenderGraph(IGraphicDevice? device = null, string name = "render-graph",
-            IRenderGraphObserver? observer = null, RenderGraphExtensions? extensions = null);
-        public CompiledRenderGraph Compile(long frameId = 0, RenderGraphCaptureOptions? capture = null);
+        public RenderGraph();
+        public GraphicsTemplateTexture InputTexture(TextureDesc description, string name = "input");
+        public GraphicsTemplateTexture CreateTexture(TextureDesc description, string name = "texture");
+        public GraphicsTemplateParameter<T> Parameter<T>();
+        public GraphicsPipelineTemplate Compile();
     }
 }
+namespace Lumyte.Graphics.Pipelines
+{
+    public sealed class GraphicsPipelineTemplate : IDisposable
+    {
+        public int PassCount { get; }
+        public int TextureCount { get; }
+        public void Dispose();
+    }
+    public sealed class GraphicsPipelineTemplateBuilder
+    {
+        public GraphicsTemplateTexture InputTexture(TextureDesc description, string name = "input");
+        public GraphicsTemplateTexture CreateTexture(TextureDesc description, string name = "texture");
+        public GraphicsTemplateBuffer<T> CreateBuffer<T>(BufferDesc<T> description,
+            string name = "buffer") where T : unmanaged;
+        public GraphicsTemplateBuffer<T> InputBuffer<T>(BufferDesc<T> description,
+            string name = "buffer-input") where T : unmanaged;
+        public GraphicsTemplateParameter<T> Parameter<T>();
+        public GraphicsTemplatePass AddPass(string name, Action<GraphicsTemplateContext> record);
+        public GraphicsTemplatePass AddPass<T>(string name,
+            Func<GraphicsTemplatePreparationContext, T> prepare,
+            Action<GraphicsTemplateContext, T> record) where T : class, IDisposable;
+        public GraphicsPipelineTemplate Compile();
+    }
+    public class GraphicsPipelineBuilder : IDisposable
+    {
+        public GraphicsPipelineTemplateInstance Invoke(GraphicsPipelineTemplate template,
+            IReadOnlyDictionary<GraphicsTemplateTexture, GraphicsPipelineTexture>? inputs = null,
+            GraphicsTemplateArguments? arguments = null);
+        public CompiledGraphicsPipeline Compile(long frameId = 0,
+            GraphicsPipelineCaptureOptions? capture = null);
+    }
+}
 namespace Lumyte.Graphics.ImageEffects
 {
     public abstract record ImageEffectDefinition
     {
-        public abstract EffectImage AppendPasses(EffectPreparationContext context,
-            RenderGraph plan, ReadOnlySpan<EffectImage> inputs);
+        public abstract EffectTemplateImage DeclarePasses(EffectTemplateContext context,
+            GraphicsPipelineTemplateBuilder plan, ReadOnlySpan<EffectTemplateImage> inputs);
     }
+    public readonly record struct EffectImageSchema(EffectPixelRect Bounds,
+        EffectColorSemantic ColorSemantic, TextureDesc Description);
+    public sealed class ImageEffectPipeline
+    {
+        public ImageEffectGraphicsTemplate Specialize(ReadOnlySpan<EffectImageSchema> inputs,
+            EffectColorSemantic generatorSemantic = EffectColorSemantic.DisplayLinear);
+    }
+    public sealed class ImageEffectGraphicsTemplate : IDisposable
+    {
+        public GraphicsPipelineTemplate Template { get; }
+        public EffectImage Invoke(GraphicsPipelineBuilder builder,
+            ReadOnlySpan<EffectImage> inputs, ImageEffectShaders? shaders = null);
+        public void Dispose();
+    }
 }
```

AddRenderGraphの受け口はRenderGraph assembly側にあり、sourceは未CompileのRenderGraphとする。ImageEffectsの通常Append拡張は下位builderを受け取り、明示的に再利用する場合の入口はImageEffectGraphicsTemplate.Invokeとする。

## 検討した代替案

- RenderGraphの実装を下位へ移して継承するだけ: 管理は共通化できるが、再利用するtemplateという入口にならない。作者と実行builderを分ける。
- 中立のCore PipelineTemplateだけを使う: 演算の依存は表せるがGPU資源・用途・state/scope・bindingが欠ける。Graphics専用の不変IRを追加する。
- builder callbackを保存して毎回authoringを再生する: 実装は簡単だが解析済みトポロジーを再利用できず、native状態の隠れたcaptureも生む。明示的なmetadataとrecord/preparation recipeを保存する。

## 結果と影響

RenderGraphとeffectは同じGraphicsテンプレートを経由し、一つの下位compilerが展開後のカリング・barrier・寿命を扱える。作者API・Compileの戻り値・custom effect overrideは変更される。画像の仕様が変わる場合はspecializationが必要であり、CPU宣言の省略とGPU実行・結果cacheは別である。

受入条件は二回Invokeのidentity分離、出力再利用、未使用挿入のculling、template閉鎖後の既存consumer維持、正確なinput binding・型・画像仕様検査、部分挿入失敗の封印と回収retry、shader/preparation順序、buffer/range/parameter保持である。公開consumerでRenderGraph Compile→Invokeとeffect Specialize→Invokeから送信・読戻しまでを検証し、managed/software GPUの成功を実hardware/D3D12の証明とは扱わない。

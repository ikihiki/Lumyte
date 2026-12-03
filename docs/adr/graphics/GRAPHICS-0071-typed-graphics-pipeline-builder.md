# ADR-GRAPHICS-0071: Graphics builderを共通基盤としRenderGraphを上位の宣言層にする

- 状態: 提案
- 日付: 2026-12-03
- 基準コミット: `630ef5157a353644574d5199d295f2a275d18b23`

## 背景

GPU処理を型付きの値として接続する利用者は、入力の差し替え、処理定義の再利用、資源のread/write宣言、GPU完了までの保持をまとめて構築したい。基準コードのRenderGraphはpassと資源の計画を扱うが、型付きの処理定義とtemplateの入力・出力を結ぶGraphics専用builderではない。

[CORE-0010のCPU構築とtemplate](../core/CORE-0010-cpu-pipeline-execution-builder.md#テンプレートによる定義の再利用)、[GRAPHICS-0015の計画と所有権](GRAPHICS-0015-render-graph.md)、[GRAPHICS-0016の世代leaseと退役](GRAPHICS-0016-device-di-and-loss-recovery.md)を継続する。比較する実装は基準コミットのsrc/Core/Lumyte.Pipelines/PipelineTemplate.cs、src/Graphics/Lumyte.Graphics.RenderGraph/RenderGraph.cs・CompiledRenderGraph.cs、src/Graphics/Lumyte.Graphics.Abstractions/IGraphicsSubmission.csである。

## 決定

Lumyte.Graphics.Pipelinesを、型付きbuilder・template・共通資源IR・GPU計画と実行の基盤にする。RenderGraphはこの基盤を使う上位のpass宣言層とし、Compileは再利用可能なGraphicsPipelineTemplateを返す。作成済みtemplateは通常のInvokeで渡す。AddRenderGraph拡張メソッドは未CompileのRenderGraphだけを受け、内部の一時template化とInvokeを省略記法として隠す。Graphics側からRenderGraphへの依存とloweringは置かない。単一queue、hazard/barrier/culling、GPU実完了とdevice退役の契約は維持し、その実装責任を共通基盤へ移す。

### assemblyの依存方向と責務

~~~text
利用者の型付きStage / template ─────────────┐
RenderGraphのpass/resource宣言（上位DSL） ─┤
                                         ↓
Lumyte.Graphics.Pipelines
  型付き定義 / 共通GraphicsPlanBuilder・資源IR
  → hazard・culling・barrier・一時allocation計画
  → CompiledGraphicsPlan.Record → 既存command/queue/submission
  → GraphicsPipelineHostの完了・readback・出力lease・退役
                                         ↓
Lumyte.Pipelines / Graphics.Abstractions / Graphics.Shared / Graphics.Hosting
~~~

- **依存**: RenderGraph → Graphics.PipelinesをProjectReferenceで持つ。Graphics.PipelinesはRenderGraph・Drawing2D.RenderGraph・ImageEffects・Diagnostics.RenderGraphを参照せず、公開/protected宣言にもRenderGraph型を含めない。CoreのPipelines/ExecutionからGraphicsへの参照も作らない。
- **移す責任**: 基準のRenderGraph.cs/CompiledRenderGraph.csにある資源台帳、read/write/use、RAW/WAR/WAW、初期化検査、culling、barrier、transient確保、記録、出力と保持ownerを、下位の共通計画基盤へ移す。shader bindingと物理参照先の保持も同じownerへ移し、RenderGraph側に第二のcompiler/allocator/retirement ownerを残さない。
- **上位の責任**: RenderGraphTexture/Buffer/ShaderDataBuffer、RenderGraphPass/Contextは共通handle・pass・contextへの型付きviewとする。旧pass callbackを新compilerの一つのopaque passへまとめず、各resource/use/edgeを同じIRへ宣言する。上位用encoder・拡張・preparation・observerはpublicな共通hookへadapterを置き、共通側から上位の型を呼ばない。
- **互換**: 従来の一回record用CompileはCompileForRecordingへ明示改名して共通planのfacadeとして残す。新しいCompileはtemplateを返し、古い一回実行ownerと同名で混同させない。既存のpass順、full allocation hazard、discard、外部write、snapshot/診断の識別、所有移譲・失敗後の再試行を維持する。GRAPHICS-0015の資源・実GPU寿命の契約は維持し、計画実装の配置とCompileの戻り値・旧manual入口の名前を変更する。
- **共有する経路**: 型付きstageとRenderGraphから同じ共通planへ追加した仕事は、一つの資源identity、依存台帳、予算、出力rootで最終compileする。RenderGraph.Compileが確定するのは宣言DAGと型・symbolic use・出力のtemplateであり、instanceのallocationやbarrier計画ではない。展開後の全体を共通compilerが計画し、frontendごとに作った実行planを貼り合わせない。

### 利用者の変更前・変更後

**変更前の実API**では、64×64の黒いtextureを作るためにpass、出力、command、submissionを個別に扱う。以下は正常成功経路だけの抜粋である。deviceは呼び出し側が用意したReady世代で、ownerのSynchronizationContext上で実行し、await後の後始末も同じownerへ戻るものとする。失敗・待機取消時の安全な所有継続はこの単純なusing例だけでは保証できない。

~~~csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.RenderGraph;

using var graph = new RenderGraph(device, "clear");
var color = graph.CreateTexture(new TextureDesc
{
    Width = 64, Height = 64,
    Format = TextureFormat.Rgba8Unorm,
    Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled,
}, "color");
graph.AddPass("clear", context =>
{
    IRenderEncoder encoder = context.Commands.BeginRenderPass(new RenderPassDesc
    {
        ColorAttachments = [new RenderColorAttachmentDesc
        {
            View = context.CreateTextureView(color),
            LoadOp = AttachmentLoadOp.Clear,
            StoreOp = AttachmentStoreOp.Store,
            ClearValue = new ClearColor(0, 0, 0, 1),
        }],
    });
    encoder.End();
}).UseTexture(color, TextureState.ColorAttachment,
    new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), discard: true);
graph.ExportTexture(color, TextureState.Sampled,
    new BarrierScope(PipelineStage.FragmentShader, ResourceAccess.ShaderRead));
using CompiledRenderGraph plan = graph.Compile();
using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
plan.Record(commands);
commands.Finish();
using IGraphicsSubmission submission = device.Queue.Submit([commands]);
await submission.WaitAsync();
IGraphicsTexture image = plan.GetTexture(color); // 借用。以後のGPU利用も完了まで保持。
~~~

**変更後の提案API**では、同じ処理をtyped stageにして一回実行programへBuildする。以下のhost引数はアプリが構成したGraphicsPipelineHostであり、device serviceと同じ物理deviceのownerへ配送するdispatcherを借用する。hostの構成口は後掲の公開API差分に含める。ClearTextureは一つのmip/layerを持つ指定formatのtexture全体をclearし、部分上書きをdiscardとしない。

~~~csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

static async ValueTask AfterAsync(GraphicsPipelineHost host)
{
    using var builder = new GraphicsPipelineBuilder<TextureDesc>("clear");
    GraphicsValue<GraphicsTexture> color = builder.Stage("clear", builder.Input,
        GraphicsStages.ClearTexture(new ClearColor(0, 0, 0, 1), maxDeviceBytes: 16384));
    using CompiledGraphicsPipeline<TextureDesc, GraphicsTexture> program = builder.Build(color);
    await using GraphicsPipelineResult<GraphicsTexture> result = await program.ExecuteAsync(host,
        new TextureDesc
        {
            Width = 64, Height = 64, Format = TextureFormat.Rgba8Unorm,
            Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled,
        });
    await using GraphicsOutputLease lease = result.RetainOutputs();
    await host.OnOwnerAsync(() =>
    {
        IGraphicsTexture image = lease.GetTexture(result.Value);
        Console.WriteLine(image.Width); // 64。readbackや追加GPU workはしない。
    });
}
~~~

### 明示templateとAddRenderGraphの入口を分ける

再利用するtemplateは専用GraphicsPipelineTemplateBuilderで作ってInvokeへ渡す。AddRenderGraphはRenderGraphを明示的に一度templateへ変換する手間を省くための別入口であり、作成済みtemplateを受けるoverloadは置かない。以下は提案APIで、usingはSystem、Lumyte.Graphics.Abstractions、Lumyte.Graphics.Pipelines、Lumyte.Graphics.RenderGraphとする。入力texture descriptorはhost入力のままで、実device資源をCompile時に捕捉しない。

~~~csharp
using var graph = new RenderGraph<GraphicsHost<TextureDesc>>(
    "clear-graph", GraphicsShapes.Host<TextureDesc>());
RenderGraphTexture color = graph.CreateTexture(graph.Input, maxDeviceBytes: 16384, name: "color");
graph.AddPass("clear", pass =>
{
    IRenderEncoder encoder = pass.Commands.BeginRenderPass(new RenderPassDesc
    {
        ColorAttachments = [new RenderColorAttachmentDesc
        {
            View = pass.CreateTextureView(color),
            LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store,
            ClearValue = new ClearColor(0, 0, 0, 1),
        }],
    });
    encoder.End();
}).UseTexture(color, TextureState.ColorAttachment,
    new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), discard: true);
using var definition = new GraphicsPipelineTemplateBuilder<GraphicsHost<TextureDesc>>(
    "clear-template", GraphicsShapes.Host<TextureDesc>());
var declared = definition.AddRenderGraph("clear", graph, graph.Value(color), definition.Input);
using GraphicsPipelineTemplate<GraphicsHost<TextureDesc>, GraphicsTexture> template = definition.Build(declared);

using var builder = new GraphicsPipelineBuilder<TextureDesc>("frame");
GraphicsValue<GraphicsTexture> output = builder.Invoke("clear", template, builder.Input);
using CompiledGraphicsPipeline<TextureDesc, GraphicsTexture> program = builder.Build(output);
// program.ExecuteAsync(host, desc)は従来例と同じGPU完了・Result/leaseの契約。
~~~

一回の直接挿入だけなら、上例のdefinition作成・Build・Invokeを次のコードへ差し替える。graphの宣言部分は同じであり、両方の例を同一graphへ順に実行するものではない。

~~~csharp
using var builder = new GraphicsPipelineBuilder<TextureDesc>("frame");
GraphicsValue<GraphicsTexture> output = builder.AddRenderGraph(
    "clear", graph, graph.Value(color), builder.Input);
using var program = builder.Build(output);
~~~

AddRenderGraphの内部だけがgraph.Compile(graphOutput)で一時templateを作り、builder.Invoke(name, temporaryTemplate, input, condition)へ渡す。callerはその一時templateを作成・保持・Disposeしない。明示的にgraph.Compileして得たtemplateを再利用する場合も、渡す先はAddRenderGraphではなく通常のInvokeである。

GPU入力もsymbolic portとして扱う。`RenderGraph<GraphicsTexture>`のInputをAsTextureで上位resourceへaliasし、copyや描画を宣言してCompileできる。そのtemplateを通常のInvokeへ渡すと、上流の`GraphicsValue<GraphicsTexture>`に接続でき、`Host<GraphicsTexture>`へ隠す必要はない。

Pair入力もdevice値のまま分解できる。次は64×64 RGBA8 copyに適合する二つのtextureを入力する宣言例で、実descriptor/usage/範囲は各instanceの計画・記録前にも検査する。

~~~csharp
using var copyGraph = new RenderGraph<GraphicsPair<GraphicsTexture, GraphicsTexture>>(
    "copy-pair", GraphicsShapes.Pair(GraphicsShapes.Texture, GraphicsShapes.Texture));
var first = copyGraph.First("source", copyGraph.Input);
var second = copyGraph.Second("destination", copyGraph.Input);
RenderGraphTexture src = copyGraph.AsTexture(first);
RenderGraphTexture dst = copyGraph.AsTexture(second);
copyGraph.AddPass("copy", pass => pass.Commands.CopyTexture(
    new TextureCopyRegion { Texture = pass.GetTexture(src), Width = 64, Height = 64 },
    new TextureCopyRegion { Texture = pass.GetTexture(dst), Width = 64, Height = 64 }))
    .UseTexture(src, TextureState.CopySource, new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead))
    .UseTexture(dst, TextureState.CopyDestination, new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite));
using var copyTemplate = copyGraph.Compile(copyGraph.Value(dst));
// builder.Pair("inputs", sourceValue, destinationValue)をInvokeのinputへ渡す。
~~~

First/Secondは共通のsymbolic projectionで、pairのproducerを再実行せず依存を保つ。再帰shape、availability、ownerとinstance provenanceを継承し、default/foreign/pair未選択からの射影でdefault device値を成功として作らない。上位だけの別registryや実行時の遅いpass追加で代用しない。

- **Compile**: graphを封印し、型・所属・DAG・schema・symbolic pass/use/output・descriptor/factory・preparation/binding定義を解析して不変snapshotにする。mutable graph自体をtemplate内部から再参照しない。GPU資源確保、device取得、Record、Submitとuser record callback実行はしない。
- **templateの内容**: 戻り値は共通の解析済み定義であり、一回記録の実行planを包まない。callbackが保持してよいのはprivateなsymbolic handleと不変descriptorまたは借用の安定したhandlerであり、実allocation、frame handle、completion source、native table/domainを保存しない。実サイズはinstance入力から解決し、予約後・確保前にも検査する。
- **入口**: 作成済みtemplateは通常のInvokeへ渡す。AddRenderGraphは未Compile graphだけを受ける拡張としてRenderGraph assemblyに置き、一時Compileと公開Invokeを内部で行う。取り込みごとに全resource/pass/binding/slotをremapし、入出力をtypedに接続する。条件を全内部処理へANDし、二回挿入と一つの返り値の再利用を区別する。one opaque passの再Recordやnested submissionにはしない。
- **寿命と失敗**: pin取得・展開・予算予約・名前追加を一つのtransactionとし、失敗は追加分を戻すかbuilderをFailedSealedにする。graph.Dispose/元template.Dispose後も取得済みpinは有効。未Compile graph overloadは一時template facadeをDisposeしてもprivate pinを維持し、CompileまたはInvoke失敗時にpin/予約を失わない。raw graph overloadはbuilder/input/nameの明白な事前条件を先に検査するが、Compile成功によるgraph封印は後のInvoke失敗で戻さない。再試行用templateを手元に残したい場合は明示Compileまたは専用TemplateBuilder.Buildで作ったtemplateを通常のInvokeへ渡す。

### CPU版との共通点とGraphics固有の責務

定義の構築、typedな接続、共有producer、Branch/Merge、templateと一回実行programの区別はCPU版と揃える。Graphics固有の配送先や資源を汎用Coreへ持ち込まず、CPU用moduleへGPU commandを偽装登録しない。

- **型と実行場所**: `GraphicsHost<T>`はCPUで利用できる借用値、GraphicsTexture・`GraphicsBuffer<T>`・`GraphicsShaderData<T>`はそのinstanceに属するdevice上の論理資源を表す。`GraphicsReadback<T>`はGPU完了後に解決する読み戻し結果で、`GraphicsHost<T>`としてlowering中に読めない。
- **処理の終了**: stageのLowerが返すのは論理出力とpass宣言が揃ったという意味であり、shader・copy・GPU計算の完了ではない。programの成功は実submission完了と必要なreadbackのmap/copy/unmap完了後にだけ公開する。
- **処理範囲**: このbuilderはoffscreenの単一queue処理を所有する。Acquire/Present、外部commandへのRecord、任意の既存graphへの部分append、複数queueは新しい公開口に含めない。一回record用のRenderGraph.CompileForRecordingは同じ共通planに委譲して残し、完成した出力をlease付きで別planへimportして接続する。surface frameへ直接記録する契約ではなく、画面提示のAcquire/Wait/Signal/Presentはその既存経路の呼び出し側が所有する。
- **CPU処理**: HostStageは短い同期の入力射影・条件計算だけを行う。長いCPU仕事や非同期I/Oは既存CPU builder等で完了させた入力を渡す。GPU上のboolでHostのBranchを動かす隠れたreadback・同期は導入しない。

### 定義からGPU完了までの順序

~~~text
GraphicsPipelineBuilder.Stage / HostStage / Branch / Merge / Invoke
 → Build: 型・所属・DAG・有限予算とstage解析snapshotを確定
 → CompiledGraphicsPipeline（未実行、一回だけclaim）
 → ExecuteAsync(host, input)
 → host枠・入力/shape検査 → Ready device世代lease取得
 → owner上でstage生成・Lower → fresh GraphicsPlanBuilderへ共通IRを宣言
 → 共通compilerが全体をcompile → CompiledGraphicsPlan
 → owner上でcommand作成・Record・Finish
 → host所有台帳へ登録してからqueue.Submit
 → 実submission完了 → readbackのmap/copy/unmap
 → Resultを公開 → Result/出力leaseの返却 → owner上で後始末
~~~

- **Build**: device取得、GPU資源確保、stage生成、Lower、user handler評価、Record、Submitを行わない。stage定義のAnalyzeは純粋で、不変shape・上限・shader ABI等の安定metadataだけを返す。返されたarrayやdescriptorもsnapshotし、後からdefinitionを書き換えてprogramを変更しない。
- **Executeの入力**: TInputの参照先は借用で、消費または必要なcopyが終わるまで呼び出し側が内容を維持する。ReadOnlyMemoryは参照先の不変性を保証しない。input・slot・handle・stage instance・取消・完了sourceをtemplateに保存しない。
- **Lower**: selected stageをowner上で生成し、instance固有のGraphicsLoweringContext.Planへ共通passを宣言する。返したencoderはcallback内でEndする。Lowerやrecord callbackからFinish/Submit/Waitを呼ばず、stageごとの独立submissionを作らない。下流のGPU値は同じgraph内のhandleとして配線する。
- **全体の計画**: 論理DAGの順序には既存PipelineTemplate/CompiledPipelinePlanの制御を再利用できるが、その終了通知はloweringの終了に限定する。実GPU資源のRAW/WAR/WAW、state/scope、output root、外部write、副作用とcullingはGraphics.Pipelinesの共通compilerが扱う。CPU側の依存辺だけでGPU barrierを省略しない。
- **失敗したlowering**: instance専用の共通planなので呼び出し側の別planを部分更新しない。未公開のstage・graph・leaseと予約をhost台帳に残し、後始末の成功まで所有する。入力資源を借りただけで自動Disposeしない。

### typedな値、stage作者と資源宣言

`GraphicsValue<T>`はbuilderに属するsymbolic handleである。Pairは別producerの値を型付きで合流し、二入力HostStageはhost値だけを受ける。Lower中のTは検証済みshapeに従ったinstance固有の値となり、device値からnative allocationを直接取り出す口は持たない。

- **shape**: 許可する構造は`GraphicsHost<T>`、GraphicsTexture、`GraphicsBuffer<T>`、`GraphicsShaderData<T>`、`GraphicsReadback<T>`と、それらを組み合わせた`GraphicsPair<A,B>`である。GraphicsShapesが発行するsealedな`GraphicsValueShape<T>`で構造を記述し、外部の自己申告flagや型名だけでtrusted shapeとして受け入れない。pairは再帰的にdevice/readback区分を保つ。
- **opaqueなhost値**: `GraphicsHost<T>`内の任意のmanaged参照をreflectionでGPU資源として列挙しない。その値に隠したdevice操作やbindingは宣言済みGPU利用とは認めず、device資源は明示的なimportとdevice shapeへ移す。HostStageへdevice値・readback値を直接渡す利用は型で分けるが、任意のdelegateをsandbox化する保証ではない。
- **資源の検査**: textureのformat/usage/mip/layer、bufferの要素型・count・stride・usage、shader-dataのIShaderArgumentsと転送metadata、device identity/epoch、初期化とinitial/final scopeをlowering時にも検査する。入力依存のサイズ・上限・backend capabilityをAnalyzeの再利用で省略しない。
- **作者の接続口**: stage definitionは型付きAnalyzeとCreateを持ち、作成済みstageのLowerにはGraphicsLoweringContextを渡す。Planは同じassemblyのGraphicsPlanBuilderのborrowed viewで、current instance/owner/phaseだけ有効である。stage側からCompile/Disposeすることは拒否し、最終compileと所有物の返却は親programだけが行う。保存したPlan参照から後のphaseへ宣言を追加する操作も拒否する。Create/Importが返すGraphicsTexture/Buffer/ShaderDataは共通資源handleそのもので、別frontendへのWrap/GetHandle変換は不要とする。DescribeTextureとValidateResourceは同じ共通台帳を検査する。record callbackは下位のGraphicsPassContextを受け、native allocationは宣言検査付きのpreparation context、record callback、または完了後の出力leaseでのみ取得し、Lowerはlogical handleだけを扱う。

- **宣言と保持**: 外部importの所有leaseは先に共通plan.Retainへ成功移譲してから準備を続ける。移譲前の失敗はcallerの所有、成功後の失敗はgraphまたはhost台帳の所有とし、return後のfallible cleanupでownerが消えないようにする。UseTexture/UseBuffer、shader引数の実参照先、選択argument table全体が物理bindする資源、index/indirect/copy先も含めて宣言・保持する。semanticな読み取りだけでphysical bindingのstate/alias/lifetimeを決めない。
- **culling**: 未選択の呼び出しは全内部handler/Lowerを抑止する。選択済みの定義は検証対象に残し、純粋な未使用GPU passは共通compilerへ移した既存の規則で除去できる。外部writeやKeepAliveを必要なものまで一括してpure扱いしない。選ばれた出力shapeから到達する全資源をoutput rootへ登録する。

### 外部stage作者の入力handle利用例

以下は提案APIのcustom stageを外部assemblyに置く例である。usingはSystem、Lumyte.Graphics.Abstractions、Lumyte.Graphics.Pipelinesとする。入力textureのdescriptorを検査し、同じgraphへcopy passを追加する。実GPU命令は基準コードのCopyTextureを使い、callback contextだけを共通GraphicsPassContextへ置き換える。native allocationはLower中に取得しない。

~~~csharp
sealed class CopyTextureDefinition(ulong maxBytes)
    : IGraphicsStageDefinition<GraphicsTexture, GraphicsTexture>
{
    public GraphicsStageAnalysis<GraphicsTexture, GraphicsTexture> Analyze() => new(
        GraphicsShapes.Texture, GraphicsShapes.Texture,
        new GraphicsStageBounds { MaxPasses = 1, MaxResources = 1, MaxDeviceBytes = maxBytes });
    public IGraphicsPipelineStage<GraphicsTexture, GraphicsTexture> Create() => new CopyTextureStage(maxBytes);
}
sealed class CopyTextureStage(ulong maxBytes)
    : IGraphicsPipelineStage<GraphicsTexture, GraphicsTexture>
{
    public GraphicsTexture Lower(GraphicsLoweringContext context, GraphicsTexture input)
    {
        TextureDesc desc = context.Plan.DescribeTexture(input);
        if (desc.Format != TextureFormat.Rgba8Unorm || desc.MipLevels != 1 || desc.ArrayLayers != 1
            || checked((ulong)desc.Width * desc.Height * 4) > maxBytes)
            throw new NotSupportedException("Expected a bounded single-layer RGBA8 texture.");
        GraphicsTexture source = input;
        GraphicsTexture output = context.Plan.CreateTexture(desc with
        {
            Usage = TextureUsage.CopyDestination | TextureUsage.CopySource | TextureUsage.Sampled,
        }, "copy-output");
        context.Plan.AddPass("copy", pass => pass.Commands.CopyTexture(
            new TextureCopyRegion { Texture = pass.GetTexture(source), Width = desc.Width, Height = desc.Height },
            new TextureCopyRegion { Texture = pass.GetTexture(output), Width = desc.Width, Height = desc.Height }))
            .UseTexture(source, TextureState.CopySource, new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead))
            .UseTexture(output, TextureState.CopyDestination, new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite), discard: true);
        return output;
    }
    public void Dispose() { } // allocation/viewの所有はこのstageではなく共通plan側。
}
~~~

通常builderではStage("copy", upstream, new CopyTextureDefinition(16384))で接続する。先のClear例へ接続する場合は入力TextureDescのUsageにもCopySourceを加える。入力のCopySource usageは共通compilerのuse検査でも確認し、不一致をimplicit変換で補わない。default/別instance/別planの入力は共通ValidateResource/DescribeTextureとpass宣言で拒否する。

### live資源準備とbindingを共通側へ移す境界

元のIRenderGraphPreparationは単なるlifetimeではない。共通Recordはculling後のlive資源を確保し、登録順のIGraphicsPreparation.Prepareを完了してcontextを閉じてから、barrierとpass commandを記録する。この順序とcommandを公開しない準備phaseを維持する。

- **登録**: GraphicsPlanBuilder.RetainでIGraphicsPreparationの所有権を移譲する。CompiledGraphicsPlan.Retainも未記録時だけ同じ登録を受ける。登録・検証失敗前のownerはcallerに残し、成功後はplanがDispose retryまで所有する。
- **解決**: GraphicsPreparationContext.LivePassesは実記録順の安定したidentityで、名前では照合しない。GetTexture/GetBuffer/GetShaderDataとsampled view作成は、そのlive passに宣言された資源・access/range/stateだけを解決し、foreign/culled pass、未宣言read、失効contextを拒否する。準備中も確保済みallocation/viewの借用取得を認めるが、GPU command/Submit/Waitは許可しない。
- **shader binding**: CreateBindings/AttachBindingsとGraphicsShaderBindingsが、元のGraphShaderResourceOwner/GraphBindingLookup/GraphPreparedPayloadExtensionsのtyped registration・range/access・ArgumentTablePlan・sampler cacheを一括して所有する。登録自体はUse宣言の代用ではなく、全物理bindingの宣言・保持・容量を確認してからlive passの準備でresolved callbackを呼ぶ。ShaderArtifact/IShaderArgumentsの転送metadataを再利用し、reflectionで再発見しない。別planのmodule、未attach、複数consumerへの不正attachを拒否する。
- **上位への接続**: IRenderGraphPreparationを保持する上位adapterは下位IGraphicsPreparationを実装し、current GraphicsPreparationContextを包むRenderGraphPreparationContextを構成する新しい内部constructorを持つ。LivePassesとresource/useは同一identityの対応表で変換し、publicな下位resolverだけを使う。共通側はIRenderGraphPreparationへのOfType検査や上位internal/private constructorを使わない。
- **記録と保持**: pass callback用のRenderGraphContextもGraphicsPassContextに対する新しい上位wrapper constructorへ切り替える。GetGpuRefは下位のpass-default lookupへ委譲し、上位が明示GraphicsShaderBindingsを保存していなくても同じ宣言から参照を解決する。RenderGraphRenderEncoder/ComputeEncoderは下位GraphicsRenderEncoder/ComputeEncoderを保持してSetArguments/Draw/Dispatchを転送する。IShaderReferenceMetadataに基づくSelectArguments、attachment除外、ValidateExecution/Lookupとargument admissionの導入・解除は下位encoderと共通binding ownerが所有し、上位は別のtable/domainを再構築しない。宣言済みGpuRef/BeginRenderPass/BeginComputePassとprepared payloadは共通binding ownerへ委譲し、二重のtable/domainや別allocatorを作らない。context wrapperだけを閉じても、retained owner/callback captureは実GPU完了と最後の出力pinまで残す。

### templateと独立instance

専用GraphicsPipelineTemplateBuilder.Buildは実行権やGPU所有物を持たない不変定義を返す。templateの入力はconstructorでtrusted shapeを指定したschemaそのもので、host値・device値・pairを受け入れる。hostへ登録して外部TInputから実行できるのは`GraphicsHost<TInput>`を入力とするtemplateだけであり、device入力templateは現在builderの同一graph内でInvokeする。通常builderとtemplate builderは同じInvoke契約を使い、template自体にPrepare/Execute/Resetを追加しない。

~~~csharp
using var source = new GraphicsPipelineTemplateBuilder<GraphicsHost<TextureDesc>>(
    "clear-definition", GraphicsShapes.Host<TextureDesc>());
var color = source.Stage("clear", source.Input,
    GraphicsStages.ClearTexture(new ClearColor(0, 0, 0, 1), maxDeviceBytes: 16384));
using GraphicsPipelineTemplate<GraphicsHost<TextureDesc>, GraphicsTexture> template = source.Build(color);
using GraphicsTemplateBinding<TextureDesc, GraphicsTexture> binding = host.RegisterTemplate(
    "clear", template, new GraphicsTemplateOptions { MaxInstances = 2 });
template.Dispose(); // 登録済みのprivateな定義pinは維持。
using CompiledGraphicsPipeline<TextureDesc, GraphicsTexture> instance = binding.CreateInstance();
// instance.ExecuteAsync(host, input)を一度だけ呼び、結果のleaseまで返してから枠を再利用。
~~~

GPUからGPUへの再利用もhost値へ隠さず表す。次は上流textureを引数に取るtemplateで、hostの外部入力から直接Executeするものではない。

~~~csharp
using var source = new GraphicsPipelineTemplateBuilder<GraphicsTexture>(
    "copy-definition", GraphicsShapes.Texture);
using GraphicsPipelineTemplate<GraphicsTexture, GraphicsTexture> copy = source.Build(
    source.Stage("copy", source.Input, new CopyTextureDefinition(16384)));
using var builder = new GraphicsPipelineBuilder<TextureDesc>("clear-and-copy");
var upstream = builder.Stage("clear", builder.Input,
    GraphicsStages.ClearTexture(new ClearColor(0, 0, 0, 1), 16384));
var copied = builder.Invoke("copy-instance", copy, upstream);
using var program = builder.Build(copied);
// ExecuteAsyncへ渡すTextureDescはCopySourceも含むusageとする。
~~~

- **共有の単位**: 一つのInvoke内のproducerは一度だけ、二回のInvokeは独立した呼び出し箇所となる。返されたhandleの再利用だけが共有を表す。入れ子は確定済みtemplateだけを受け入れ、全内部node/slot/資源の識別をremapする。
- **条件と合流**: Branchは`GraphicsHost<bool>`だけを受ける。conditionをcall開始条件へANDし、identity・未使用副作用・Any合流を含む全内部処理をgateする。外側producerの実行条件は変えない。未選択出力は利用不可で、default値を成功出力にしない。Mergeは候補の終端を待ち有効値が一つであることを要求し、device候補は両経路のshapeと要素型の一致をBuildで検査する。入力依存のformat/usage/extentは選択側をLowerした時点で後続stageの必要条件と照合し、比較のために未選択stageをLowerしたり資源を確保したりしない。
- **挿入のtransaction**: 展開後のnode・edge・制御点・解析snapshot保持量をchecked計数し、予約してから追加する。names/slot map/producer/shape/pin/予約をcheckpointし、失敗は追加分だけ戻す。戻せないときはFailedSealedとして以後のStage/Invoke/Buildを拒否し、到達可能なownerから返却を再試行する。
- **pinと閉鎖**: template.DisposeとInvoke/RegisterTemplateのpin取得を線形化する。既存caller/template/bindingに取り込んだprivate payloadは有効なままで、閉鎖済みpublic facadeへ再アクセスしない。binding.Disposeも新規CreateInstanceだけを閉じ、作成済みprogramを失効させない。stage definitionとcaptureは借用であり、同時利用の同期は作者が所有する。
- **CPU版との差**: Graphicsには新しいExecution moduleやDeclareを作らない。host.RegisterTemplateは不変定義をpinするだけで、frame資源やGPU portを登録しない。CreateInstanceでfreshな一回実行状態を作り、Executeごとにそのhostのdevice世代を確定する。bindingから作成したprogramも別hostへのExecuteを拒否し、device-boundのnative資源をtemplateへ固定captureしない。

### 容量、取消、失敗時の所有者

GPUが利用し得る資源と出力leaseが生きている間は、成功・取消・例外にかかわらずownerと容量を残す。

- **予約の順序**: hostのframe数、template bindingのMaxInstances、logical node/edge/control、pass/resource数、CPU snapshotとdevice資源のdescriptor由来byte量を、該当する成長・確保より前に予約する。共有allocationはownerごとに一度、呼び出しの仕事量は各回に計上する。Analyzeが申告するselected stageの上限をCreate/Lower前に予約し、builtin stageは実descriptorも確保前に検査する。共通plan自身もresource/useの追加とRecord時の確保より前に実descriptor・count・byte上限を検査し、stage上限との不一致を拒否する。custom stageは上限内で宣言し、callback内の未申告native確保を行わない契約を負う。この境界は任意の作者コードのsandboxではなく、native driverの非公開overheadや未申告動作を含む物理VRAM上限とは主張しない。
- **MaxInstances**: 既定1、正値だけを受け入れ登録時にsnapshotする。未実行programも枠を保持する。生成失敗は追加予約を戻し、空きを待ちながらownerを占有するbusy loopはしない。成功した実行では枠の保持先をResultの共有ownerへ移し、program.Disposeだけで枠を返さない。最後の出力leaseとResult、GPU利用、後始末が全て終了してから一度だけ返す。hostのmaxFramesは実行を開始したframeから結果・退役までの全体枠であり、bindingの作成済みprogram数とは別に検査する。host全体の既定枠も1なので、複数frameを同時に保持する場合はhost側の上限も明示的に増やす。
- **取消前後**: claim後の取消・受付拒否・失敗もそのprogramの一回実行権を消費する。submit前なら新しい仕事を抑止して準備物を返す。submit受理後は待機の取消をGPU完了に読み替えず、実完了または安全な退役まで保持してから取消を通知する。呼び出し側tokenで待機wrapperだけを中断してownerを手放さない。
- **送信のtransaction**: Record/Finishを終えたplan・command・device leaseをhost台帳へ置いてからSubmitする。Submit例外に未送信の保証がない場合はSubmissionUnknownとして保持する。実際の完了、未送信の確証、または当該旧deviceの安全な退役以外で資源を解放しない。commandのDisposeやsubmissionのDisposeを送信されなかった証拠にしない。
- **device loss**: loss通知とretirement完了は別である。同じraw device/epochでIGraphicDevice.WaitForRetirementAsyncまたはserviceの旧epoch退役を確認し、新しいReady世代へ参照を読み替えない。確定できなければ失敗を返してUnretiredCountと台帳を残し、host.RetireAsyncで再試行する。healthなdeviceで確認不能な送信をタイムアウトだけで破棄しない。
- **公開と後始末**: GPU完了後のreadbackと準備専用一時物の解放など、発行前のfallible処理に成功してからResultへownerを移す。生成したstageと出力に必要な資源ownerはResultの共有ownerへ保持し、出力pinより先にDisposeしない。stage instanceはprivateなIGraphicsLifetime adapterで共通planへ一度だけ移譲し、移譲前の失敗だけhost台帳が所有する。graphへ移譲した同じstageをhostから重ねてDisposeせず、planのview/allocationと依存するstage/外部ownerを正しい逆依存順で返す。失敗した後始末はhost側に保持し、同じ解放を二重実行せず未解放部分だけを再試行する。host.DisposeAsyncは生存program/frame/result/出力pin/退役待ちがあれば拒否し、新しいworkerや無期限待機を隠して追加しない。device serviceとdispatcher自体は借用のままにする。

### 出力、readbackと既存RenderGraphへの受け渡し

成功ResultはGPU実完了を経た出力を所有し、native資源を使う利用者へ独立したGraphicsOutputLeaseを発行する。

- **出力pin**: Result.DisposeAsyncは新規RetainOutputsを閉じて自己参照を返す。先に取得したleaseは有効なままとし、最後の参照まで元の共通plan・view・allocation・stage所有物と容量を保持する。GetTexture等の戻り値はそのleaseからの借用であり、別submissionで使うならその実完了までleaseを保持する。
- **別graph**: owner上で取得した出力allocationを既存graphへImportし、そのgraph.Retainへ専用のleaseを成功移譲する。これらのgetterは元producer完了時のsnapshotだけであり、現在のallocation状態を照会・追跡するAPIではない。最初の外部利用かつ途中の利用がない場合だけ、このsnapshotをinitial state/scopeに使える。元Resultを閉じても移譲済みpinは残る。これはresource importであり、古いcompiled planのcallbackを一つのopaque passとして再実行する機構ではない。
- **外部aliasと状態**: 同じoutputの複数leaseは同一allocationをaliasする。callerはlease間・graph間の利用順、writeの排他とread/write hazardをまとめて所有し、単一queueだから自動同期されると考えない。外部graph Aが書いた後にgraph Bへ渡す場合は、Aの成功済みCompiledGraphicsPlan.GetFinalTextureState/GetFinalScope（RenderGraph facadeでも同じ値）をcallerの直列化した状態台帳へ反映し、その更新値でBへimportする。元producer snapshotへ巻き戻さない。並行利用では共通の宣言済み計画へまとめるか、明示的な順序と最終state/scopeの復元を保証する。leaseは寿命pinであり、cross-graph state trackerや排他lockではない。
- **readback**: `GraphicsReadback<T>`はcopy先とpost-completion map/copy/unmapを表す。Result.Readbackはmanaged snapshotだけを返す。GPU bufferをHostStageへ渡すimplicit mapや、lowering中にGPU futureを読む口を持たない。readback後のCPU値を入力とする次の処理は別の一回実行programに渡す。
- **thread**: Lower/Record/Submit、native view/資源の操作と最終解放はdispatcherが確認するownerで行う。submission待機はそのthreadを同期blockしない。Result/leaseのDisposeAsyncはownerへの配送を待つが新しいGPU完了待ちは開始しない。IGraphicsLifetime.Disposeはowner accessと既知の外部GPU利用終了を要求し、違反時はownerを保持して例外にする。

### 公開API差分

比較元は冒頭のmain固定SHAである。追加先はsrc/Graphics/Lumyte.Graphics.Pipelinesで、Pipelines・Graphics.Abstractions・Graphics.Shared・Hostingに依存する。RenderGraphからこのassemblyへの参照を追加し、逆参照は置かない。Core/Execution/Abstractionsの既存公開APIは変更しない。以下は提案する主要な宣言であり、既存実装ではない。

~~~diff
+namespace Lumyte.Graphics.Pipelines
+{
+    public readonly record struct GraphicsHost<T>(T Value);
+    public readonly struct GraphicsTexture;
+    public readonly struct GraphicsBuffer<T> where T : unmanaged;
+    public readonly struct GraphicsShaderData<T> where T : struct, IShaderArguments;
+    public readonly struct GraphicsReadback<T> where T : unmanaged;
+    public readonly record struct GraphicsPair<A, B>(A First, B Second);
+    public readonly struct GraphicsValue<T>; // default・他builderの値を拒否。
+    public readonly struct GraphicsCondition; // defaultは無条件。
+    public readonly struct GraphicsBranch
+    {
+        public GraphicsCondition True { get; }
+        public GraphicsCondition False { get; }
+    }
+    public sealed class GraphicsValueShape<T>; // constructorは非公開。
+    public static class GraphicsShapes
+    {
+        public static GraphicsValueShape<GraphicsHost<T>> Host<T>();
+        public static GraphicsValueShape<GraphicsTexture> Texture { get; }
+        public static GraphicsValueShape<GraphicsBuffer<T>> Buffer<T>() where T : unmanaged;
+        public static GraphicsValueShape<GraphicsShaderData<T>> ShaderData<T>() where T : struct, IShaderArguments;
+        public static GraphicsValueShape<GraphicsReadback<T>> Readback<T>() where T : unmanaged;
+        public static GraphicsValueShape<GraphicsPair<A, B>> Pair<A, B>(
+            GraphicsValueShape<A> first, GraphicsValueShape<B> second);
+    }
+    public sealed record GraphicsStageBounds
+    {
+        public int MaxPasses { get; init; }
+        public int MaxResources { get; init; }
+        public ulong MaxHostBytes { get; init; }
+        public ulong MaxDeviceBytes { get; init; }
+    }
+    public sealed record GraphicsStageAnalysis<A, O>(
+        GraphicsValueShape<A> Input, GraphicsValueShape<O> Output, GraphicsStageBounds Bounds);
+    public interface IGraphicsStageDefinition<A, O>
+    {
+        GraphicsStageAnalysis<A, O> Analyze(); // 純粋・snapshot可能。deviceに触れない。
+        IGraphicsPipelineStage<A, O> Create(); // selectedなinstance準備時だけ。
+    }
+    public interface IGraphicsPipelineStage<A, O> : IDisposable
+    {
+        O Lower(GraphicsLoweringContext context, A input); // GPU完了ではない。
+    }
+    public sealed class GraphicsLoweringContext
+    {
+        public GraphicsPlanBuilder Plan { get; } // current instance/owner/phaseだけ。
+        public GraphicsReadback<T> Readback<T>(GraphicsBuffer<T> source, ulong maxElements)
+            where T : unmanaged;
+    }
+    public interface IGraphicsLifetime : IDisposable
+    {
+        void Validate(); // 所有権移譲・記録前に世代と生存を確認。
+    }
+    public interface IGraphicsPreparation : IGraphicsLifetime
+    {
+        // culling・live allocation確保後、最初のGPU command記録前。一回だけ。command操作なし。
+        void Prepare(GraphicsPreparationContext context);
+    }
+    public sealed class GraphicsPreparationContext
+    {
+        public IReadOnlyList<GraphicsPassDeclaration> LivePasses { get; }
+        public IGraphicsTexture GetTexture(GraphicsPassDeclaration pass, GraphicsTexture texture);
+        public IGraphicsTextureView CreateTextureView(GraphicsPassDeclaration pass,
+            GraphicsTexture texture, TextureViewDesc? description = null);
+        public IGraphicsBuffer<T> GetBuffer<T>(GraphicsPassDeclaration pass,
+            GraphicsBuffer<T> buffer, ArgumentBufferAccess access = ArgumentBufferAccess.Read)
+            where T : unmanaged;
+        public IGraphicsShaderDataBuffer<T> GetShaderDataBuffer<T>(GraphicsPassDeclaration pass,
+            GraphicsShaderData<T> buffer) where T : struct, IShaderArguments;
+    }
+    public sealed class GraphicsShaderBindings
+    {
+        public ShaderResources Resources { get; } // 借用module。callerはDispose/別plan移譲をしない。
+        public void Texture(GraphicsTexture texture,
+            Action<IGpuRef<IGraphicsTextureView>> resolved, TextureViewDesc? description = null);
+        public void Buffer<T>(GraphicsBuffer<T> buffer, ulong offset, ulong count,
+            Action<IGpuRef<T>> resolved, ArgumentBufferAccess access = ArgumentBufferAccess.Read)
+            where T : unmanaged;
+        public void ShaderData<T>(GraphicsShaderData<T> buffer, ulong offset, ulong count,
+            Action<IGpuRef<T>> resolved) where T : struct, IShaderArguments;
+        public void Sampler(SamplerDesc description, Action<IGpuRef<IGraphicsSampler>> resolved);
+        public void Sampler(IGraphicsSampler sampler, Action<IGpuRef<IGraphicsSampler>> resolved);
+    }
+    public readonly record struct GraphicsPlanRun(Guid GraphId, Guid RunId, long FrameId);
+    public readonly struct GraphicsPlanStatistics; // boundedな件数値。上位型を含めない。
+    public sealed class GraphicsPlanSnapshot; // detachedな診断data。native/callback/ownerを保持しない。
+    public sealed record GraphicsPlanCaptureOptions { public ulong MaxBytes { get; init; } = 4 * 1024 * 1024; }
+    public interface IGraphicsPlanObserver
+    {
+        bool IsEnabled { get; }
+        IDisposable? Begin(GraphicsPlanRun run, string operation);
+        void Compiled(GraphicsPlanRun run, GraphicsPlanStatistics statistics, GraphicsPlanSnapshot? snapshot);
+        void Recorded(GraphicsPlanRun run);
+        void Failed(GraphicsPlanRun run, Exception error);
+    }
+    public sealed class GraphicsPlanBuilder : IDisposable
+    {
+        public GraphicsPlanBuilder(IGraphicDevice? device = null, string name = "graphics-plan",
+            GraphicsPipelineBudget? budget = null, IGraphicsPlanObserver? observer = null);
+        public GraphicsTexture CreateTexture(TextureDesc description, string? name = null);
+        public GraphicsBuffer<T> CreateBuffer<T>(BufferDesc<T> description, string? name = null)
+            where T : unmanaged;
+        public GraphicsShaderData<T> CreateShaderDataBuffer<T>(ShaderArtifact artifact,
+            ulong count, string? name = null) where T : struct, IShaderArguments;
+        public GraphicsTexture ImportTexture(IGraphicsTexture texture, TextureState initialState,
+            BarrierScope initialScope, string? name = null);
+        public GraphicsBuffer<T> ImportBuffer<T>(IGraphicsBuffer<T> buffer,
+            BarrierScope initialScope, string? name = null) where T : unmanaged;
+        public GraphicsShaderData<T> ImportShaderDataBuffer<T>(IGraphicsShaderDataBuffer<T> buffer,
+            BarrierScope initialScope, string? name = null) where T : struct, IShaderArguments;
+        public TextureDesc DescribeTexture(GraphicsTexture texture);
+        public void ValidateResource(GraphicsTexture texture);
+        public void ValidateResource<T>(GraphicsBuffer<T> buffer) where T : unmanaged;
+        public void ValidateResource<T>(GraphicsShaderData<T> buffer) where T : struct, IShaderArguments;
+        public GraphicsPassDeclaration AddPass(string name, Action<GraphicsPassContext> record);
+        public void MarkOutput(GraphicsTexture texture);
+        public void MarkOutput<T>(GraphicsBuffer<T> buffer) where T : unmanaged;
+        public void MarkOutput<T>(GraphicsShaderData<T> buffer) where T : struct, IShaderArguments;
+        public void ExportTexture(GraphicsTexture texture, TextureState state, BarrierScope scope);
+        public void ExportBuffer<T>(GraphicsBuffer<T> buffer, BarrierScope scope) where T : unmanaged;
+        public void ExportShaderDataBuffer<T>(GraphicsShaderData<T> buffer, BarrierScope scope)
+            where T : struct, IShaderArguments;
+        public void Retain(IGraphicsLifetime lifetime); // preparationもここで所有移譲して登録。
+        public GraphicsShaderBindings CreateBindings();
+        public void AttachBindings(GraphicsPassDeclaration pass, GraphicsShaderBindings bindings);
+        public CompiledGraphicsPlan Compile(long frameId = 0, GraphicsPlanCaptureOptions? capture = null);
+        public void Dispose();
+    }
+    public sealed class GraphicsPassDeclaration
+    {
+        public GraphicsPassDeclaration UseTexture(GraphicsTexture texture, TextureState state,
+            BarrierScope scope, bool discard = false);
+        public GraphicsPassDeclaration UseBuffer<T>(GraphicsBuffer<T> buffer,
+            BarrierScope scope, bool discard = false) where T : unmanaged;
+        public GraphicsPassDeclaration UseShaderDataBuffer<T>(GraphicsShaderData<T> buffer,
+            BarrierScope scope, bool discard = false) where T : struct, IShaderArguments;
+        public GraphicsPassDeclaration UseTexture(GraphicsTexture texture, TextureViewDesc view,
+            TextureState state, BarrierScope scope);
+        public GraphicsPassDeclaration UseBuffer<T>(GraphicsBuffer<T> buffer, ulong offset, ulong count,
+            BarrierScope scope, bool discard = false) where T : unmanaged;
+        public GraphicsPassDeclaration UseShaderDataBuffer<T>(GraphicsShaderData<T> buffer,
+            ulong offset, ulong count, BarrierScope scope, bool discard = false)
+            where T : struct, IShaderArguments;
+        public GraphicsPassDeclaration UseSampler(SamplerDesc description);
+        public GraphicsPassDeclaration UseSampler(IGraphicsSampler sampler);
+        public GraphicsPassDeclaration DependsOn(GraphicsPassDeclaration pass);
+        public GraphicsPassDeclaration KeepAlive();
+    }
+    public sealed class GraphicsPassContext
+    {
+        public IGraphicsCommandBuffer Commands { get; } // callback中だけ。Finish/Submit禁止。
+        public IGpuRef<IGraphicsTextureView> GetGpuRef(GraphicsTexture texture, TextureViewDesc? view = null);
+        public IGpuRef<T> GetGpuRef<T>(GraphicsBuffer<T> buffer, ulong offset = 0, ulong? count = null)
+            where T : unmanaged;
+        public IGpuRef<T> GetGpuRef<T>(GraphicsShaderData<T> buffer, ulong offset = 0, ulong? count = null)
+            where T : struct, IShaderArguments;
+        public IGpuRef<IGraphicsSampler> GetGpuRef(SamplerDesc description);
+        public IGpuRef<IGraphicsSampler> GetGpuRef(IGraphicsSampler sampler);
+        public GraphicsRenderEncoder BeginRenderPass(GraphicsRenderPassDesc description);
+        public GraphicsComputeEncoder BeginComputePass(string? label = null);
+        public void BindArguments(GraphicsShaderBindings bindings, IRenderEncoder encoder);
+        public void BindArguments(GraphicsShaderBindings bindings, IComputeEncoder encoder);
+        public IGraphicsTexture GetTexture(GraphicsTexture texture);
+        public IGraphicsBuffer<T> GetBuffer<T>(GraphicsBuffer<T> buffer) where T : unmanaged;
+        public IGraphicsShaderDataBuffer<T> GetShaderDataBuffer<T>(GraphicsShaderData<T> buffer)
+            where T : struct, IShaderArguments;
+        public IGraphicsTextureView CreateTextureView(GraphicsTexture texture, TextureViewDesc? description = null);
+    }
+    public sealed record GraphicsColorAttachmentDesc
+    {
+        public required GraphicsTexture Texture { get; init; }
+        public TextureViewDesc? ViewDesc { get; init; }
+        public required AttachmentLoadOp LoadOp { get; init; }
+        public required AttachmentStoreOp StoreOp { get; init; }
+        public ClearColor ClearValue { get; init; }
+    }
+    public sealed record GraphicsDepthStencilAttachmentDesc
+    {
+        public required GraphicsTexture Texture { get; init; }
+        public TextureViewDesc? ViewDesc { get; init; }
+        // Depth/Stencil LoadOp・StoreOp・ClearValueは既存descriptorと同じ契約。
+    }
+    public sealed record GraphicsRenderPassDesc
+    {
+        public string? Label { get; init; }
+        public IReadOnlyList<GraphicsColorAttachmentDesc> ColorAttachments { get; init; } = [];
+        public GraphicsDepthStencilAttachmentDesc? DepthStencilAttachment { get; init; }
+    }
+    public sealed class GraphicsRenderEncoder
+    {
+        public void SetPipeline(IGraphicsPipeline pipeline);
+        public void SetArguments<T>(in T arguments) where T : struct, IShaderArguments;
+        public void SetArguments<T>(in T arguments, string rootParameter = "arguments",
+            string? shaderTypeName = null) where T : unmanaged;
+        public void Draw(uint vertexCount, uint instanceCount = 1, uint firstVertex = 0, uint firstInstance = 0);
+        public void DrawIndexed(uint indexCount, uint instanceCount = 1, uint firstIndex = 0,
+            int baseVertex = 0, uint firstInstance = 0);
+        // index/indirect/viewport等の残るencoder操作も既存の検査・保持契約で下位へ移す。
+        public void End();
+    }
+    public sealed class GraphicsComputeEncoder
+    {
+        public void SetPipeline(IGraphicsComputePipeline pipeline);
+        public void SetArguments<T>(in T arguments) where T : struct, IShaderArguments;
+        public void SetArguments<T>(in T arguments, string rootParameter = "arguments",
+            string? shaderTypeName = null) where T : unmanaged;
+        public void Dispatch(uint groupCountX, uint groupCountY = 1, uint groupCountZ = 1);
+        public void DispatchIndirect(BufferSlice<DispatchIndirectArguments> arguments);
+        public void End();
+    }
+    public sealed class CompiledGraphicsPlan : IDisposable
+    {
+        public GraphicsPlanRun Run { get; }
+        public GraphicsPlanStatistics Statistics { get; }
+        public GraphicsPlanSnapshot? Snapshot { get; }
+        public IReadOnlyList<string> PassNames { get; }
+        public IReadOnlyList<string> CulledPassNames { get; }
+        // 低水準一回record。Finish/Submit/Waitはしない。GPU安全性はmanual callerが保証。
+        public void Record(IGraphicsCommandBuffer commands);
+        public IGraphicsTexture GetTexture(GraphicsTexture output);
+        public IGraphicsBuffer<T> GetBuffer<T>(GraphicsBuffer<T> output) where T : unmanaged;
+        public IGraphicsShaderDataBuffer<T> GetShaderDataBuffer<T>(GraphicsShaderData<T> output)
+            where T : struct, IShaderArguments;
+        public TextureState GetFinalTextureState(GraphicsTexture texture);
+        public BarrierScope GetFinalScope(GraphicsTexture texture);
+        public BarrierScope GetFinalScope<T>(GraphicsBuffer<T> buffer) where T : unmanaged;
+        public BarrierScope GetFinalScope<T>(GraphicsShaderData<T> buffer) where T : struct, IShaderArguments;
+        public void Retain(IGraphicsLifetime lifetime);
+        public void Dispose(); // 元のrecord消費・GPU完了/破棄・retry契約を維持。
+    }
+    public sealed record GraphicsPipelineBudget
+    {
+        public PipelineBudget Logical { get; init; } = new();
+        public int MaxPasses { get; init; } = 4096;
+        public int MaxResources { get; init; } = 4096;
+        public ulong MaxHostBytes { get; init; } = 16 * 1024 * 1024;
+        public ulong MaxDeviceBytes { get; init; } = 256 * 1024 * 1024;
+    }
+    public sealed class GraphicsPipelineBuilder<TInput> : IDisposable
+    {
+        public GraphicsPipelineBuilder(string name, GraphicsPipelineBudget? budget = null);
+        public GraphicsValue<GraphicsHost<TInput>> Input { get; }
+        public GraphicsValue<O> Stage<A, O>(string name, GraphicsValue<A> input,
+            IGraphicsStageDefinition<A, O> definition, GraphicsCondition condition = default);
+        public GraphicsValue<GraphicsHost<O>> HostStage<A, O>(string name,
+            GraphicsValue<GraphicsHost<A>> input, Func<A, O> operation,
+            GraphicsCondition condition = default);
+        public GraphicsValue<GraphicsHost<O>> HostStage<A, B, O>(string name,
+            GraphicsValue<GraphicsHost<A>> left, GraphicsValue<GraphicsHost<B>> right,
+            Func<A, B, O> operation, GraphicsCondition condition = default);
+        public GraphicsValue<GraphicsPair<A, B>> Pair<A, B>(string name,
+            GraphicsValue<A> first, GraphicsValue<B> second);
+        public GraphicsValue<A> First<A, B>(string name, GraphicsValue<GraphicsPair<A, B>> pair);
+        public GraphicsValue<B> Second<A, B>(string name, GraphicsValue<GraphicsPair<A, B>> pair);
+        public GraphicsBranch Branch(string name, GraphicsValue<GraphicsHost<bool>> decision);
+        public GraphicsValue<T> Merge<T>(string name, GraphicsValue<T> left, GraphicsValue<T> right);
+        public GraphicsValue<O> Invoke<A, O>(string name, GraphicsPipelineTemplate<A, O> template,
+            GraphicsValue<A> input, GraphicsCondition condition = default);
+        public CompiledGraphicsPipeline<TInput, O> Build<O>(GraphicsValue<O> output);
+        public void Dispose();
+    }
+    public sealed class GraphicsTemplateDeclarations
+    {
+        public GraphicsValue<GraphicsPair<X, Y>> Pair<X, Y>(string name,
+            GraphicsValue<X> first, GraphicsValue<Y> second);
+        public GraphicsValue<X> First<X, Y>(string name, GraphicsValue<GraphicsPair<X, Y>> pair);
+        public GraphicsValue<Y> Second<X, Y>(string name, GraphicsValue<GraphicsPair<X, Y>> pair);
+        public GraphicsValue<GraphicsTexture> CreateTexture(TextureDesc description, string? name = null);
+        public GraphicsValue<GraphicsTexture> CreateTexture(GraphicsValue<GraphicsHost<TextureDesc>> description,
+            ulong maxDeviceBytes, string? name = null);
+        public GraphicsValue<GraphicsBuffer<T>> CreateBuffer<T>(BufferDesc<T> description, string? name = null)
+            where T : unmanaged;
+        public GraphicsValue<GraphicsShaderData<T>> CreateShaderDataBuffer<T>(ShaderArtifact artifact,
+            ulong count, string? name = null) where T : struct, IShaderArguments;
+        public GraphicsTemplatePass AddPass(string name, Action<GraphicsTemplatePassContext> record);
+        public void RetainFactory(Func<GraphicsTemplateInstanceContext, IGraphicsLifetime> create,
+            GraphicsStageBounds bounds); // 保存はrecipeのみ。各Invokeでfresh ownerを作る。
+    }
+    public sealed class GraphicsTemplatePass
+    {
+        public GraphicsTemplatePass UseTexture(GraphicsValue<GraphicsTexture> texture,
+            TextureState state, BarrierScope scope, bool discard = false);
+        public GraphicsTemplatePass UseBuffer<T>(GraphicsValue<GraphicsBuffer<T>> buffer,
+            BarrierScope scope, bool discard = false) where T : unmanaged;
+        public GraphicsTemplatePass UseShaderDataBuffer<T>(GraphicsValue<GraphicsShaderData<T>> buffer,
+            BarrierScope scope, bool discard = false) where T : struct, IShaderArguments;
+        public GraphicsTemplatePass UseTexture(GraphicsValue<GraphicsTexture> texture,
+            TextureViewDesc view, TextureState state, BarrierScope scope);
+        public GraphicsTemplatePass UseBuffer<T>(GraphicsValue<GraphicsBuffer<T>> buffer,
+            ulong offset, ulong count, BarrierScope scope, bool discard = false) where T : unmanaged;
+        public GraphicsTemplatePass UseShaderDataBuffer<T>(GraphicsValue<GraphicsShaderData<T>> buffer,
+            ulong offset, ulong count, BarrierScope scope, bool discard = false) where T : struct, IShaderArguments;
+        public GraphicsTemplatePass UseSampler(SamplerDesc description);
+        public GraphicsTemplatePass DependsOn(GraphicsTemplatePass pass);
+        public GraphicsTemplatePass KeepAlive();
+    }
+    public sealed class GraphicsTemplateInstanceContext
+    {
+        public T Resolve<T>(GraphicsValue<T> symbolicValue);
+        public GraphicsPassDeclaration ResolvePass(GraphicsTemplatePass symbolicPass);
+        public GraphicsShaderBindings CreateBindings(GraphicsTemplatePass symbolicPass);
+        // Graph/Commands/宣言追加を公開しない。owner生成・binding登録のphaseだけ。
+    }
+    public sealed class GraphicsTemplatePassContext
+    {
+        public GraphicsPassContext Runtime { get; } // 今回のinstance/pass/callbackだけ。
+        public T Resolve<T>(GraphicsValue<T> symbolicValue); // private remapを使う。foreign/default拒否。
+    }
+    public sealed class GraphicsPipelineTemplateBuilder<TInput> : IDisposable
+    {
+        public GraphicsPipelineTemplateBuilder(string name, GraphicsValueShape<TInput> inputShape,
+            GraphicsPipelineBudget? budget = null);
+        public GraphicsValue<TInput> Input { get; }
+        public GraphicsTemplateDeclarations Declarations { get; } // 同じtemplateのsymbolic IRへの追加口。
+        // Stage/HostStage/Branch/Merge/Invokeは通常builderと同じsignature・所属検査。
+        public GraphicsValue<O> Stage<A, O>(string name, GraphicsValue<A> input,
+            IGraphicsStageDefinition<A, O> definition, GraphicsCondition condition = default);
+        public GraphicsValue<GraphicsHost<O>> HostStage<A, O>(string name,
+            GraphicsValue<GraphicsHost<A>> input, Func<A, O> operation,
+            GraphicsCondition condition = default);
+        public GraphicsValue<GraphicsHost<O>> HostStage<A, B, O>(string name,
+            GraphicsValue<GraphicsHost<A>> left, GraphicsValue<GraphicsHost<B>> right,
+            Func<A, B, O> operation, GraphicsCondition condition = default);
+        public GraphicsValue<GraphicsPair<A, B>> Pair<A, B>(string name,
+            GraphicsValue<A> first, GraphicsValue<B> second);
+        public GraphicsValue<A> First<A, B>(string name, GraphicsValue<GraphicsPair<A, B>> pair);
+        public GraphicsValue<B> Second<A, B>(string name, GraphicsValue<GraphicsPair<A, B>> pair);
+        public GraphicsBranch Branch(string name, GraphicsValue<GraphicsHost<bool>> decision);
+        public GraphicsValue<T> Merge<T>(string name, GraphicsValue<T> left, GraphicsValue<T> right);
+        public GraphicsValue<O> Invoke<A, O>(string name, GraphicsPipelineTemplate<A, O> template,
+            GraphicsValue<A> input, GraphicsCondition condition = default);
+        public GraphicsPipelineTemplate<TInput, O> Build<O>(GraphicsValue<O> output);
+        public void Dispose();
+    }
+    public sealed class GraphicsPipelineTemplate<A, O> : IDisposable
+    {
+        public string Name { get; }
+        public int StageCount { get; }
+        public void Dispose(); // 新規importだけを閉じる。
+    }
+    public sealed record GraphicsTemplateOptions { public int MaxInstances { get; init; } = 1; }
+    public sealed class GraphicsTemplateBinding<A, O> : IDisposable
+    {
+        public string Name { get; }
+        public int MaxInstances { get; }
+        public CompiledGraphicsPipeline<A, O> CreateInstance();
+        public void Dispose(); // 作成済みinstanceは有効。
+    }
+    public sealed class CompiledGraphicsPipeline<A, O> : IDisposable
+    {
+        // 一回claim。成功はGPU完了/readback完了後。実行中Disposeは拒否。
+        public ValueTask<GraphicsPipelineResult<O>> ExecuteAsync(GraphicsPipelineHost host,
+            A input, CancellationToken cancellationToken = default);
+        public void Dispose();
+    }
+    public interface IGraphicsPipelineDispatcher
+    {
+        void VerifyAccess(); // device ownerでなければ例外。
+        // 取消は開始前だけ。開始済みactionの実完了・例外を観測してから返す。
+        ValueTask InvokeAsync(Action action, CancellationToken cancellationToken = default);
+    }
+    public sealed class GraphicsPipelineHost : IAsyncDisposable
+    {
+        // service/dispatcherは借用。MaxFramesは正値、既定1。
+        public GraphicsPipelineHost(IGraphicsDeviceService devices,
+            IGraphicsPipelineDispatcher dispatcher, GraphicsPipelineBudget? budget = null, int maxFrames = 1);
+        public int UnretiredCount { get; }
+        public GraphicsTemplateBinding<A, O> RegisterTemplate<A, O>(string name,
+            GraphicsPipelineTemplate<GraphicsHost<A>, O> template, GraphicsTemplateOptions? options = null);
+        public ValueTask OnOwnerAsync(Action action, CancellationToken cancellationToken = default);
+        public ValueTask RetireAsync(CancellationToken cancellationToken = default);
+        public ValueTask DisposeAsync(); // 生存ownerがあれば拒否。隠れたGPU waitなし。
+    }
+    public sealed class GraphicsPipelineResult<O> : IAsyncDisposable
+    {
+        public O Value { get; }
+        public GraphicsOutputLease RetainOutputs();
+        public ReadOnlyMemory<T> Readback<T>(GraphicsReadback<T> value) where T : unmanaged;
+        public ValueTask DisposeAsync();
+    }
+    public sealed class GraphicsOutputLease : IGraphicsLifetime, IAsyncDisposable
+    {
+        public IGraphicsTexture GetTexture(GraphicsTexture value);
+        public TextureState GetProducerTextureState(GraphicsTexture value);
+        public BarrierScope GetProducerTextureScope(GraphicsTexture value);
+        public BarrierScope GetProducerBufferScope<T>(GraphicsBuffer<T> value) where T : unmanaged;
+        public BarrierScope GetProducerShaderDataScope<T>(GraphicsShaderData<T> value)
+            where T : struct, IShaderArguments;
+        public IGraphicsBuffer<T> GetBuffer<T>(GraphicsBuffer<T> value) where T : unmanaged;
+        public IGraphicsShaderDataBuffer<T> GetShaderData<T>(GraphicsShaderData<T> value)
+            where T : struct, IShaderArguments;
+        public void Validate();
+        public void Dispose(); // owner上だけ。外部GPU利用完了はcallerが保証。
+        public ValueTask DisposeAsync();
+    }
+    public static class GraphicsStages
+    {
+        public static IGraphicsStageDefinition<GraphicsHost<TextureDesc>, GraphicsTexture>
+            ClearTexture(ClearColor color, ulong maxDeviceBytes);
+        public static IGraphicsStageDefinition<GraphicsBuffer<T>, GraphicsReadback<T>>
+            Readback<T>(ulong maxElements) where T : unmanaged;
+    }
+}
~~~

### RenderGraph側のCompile・拡張メソッドと移行差分

RenderGraphの再利用Compileは共通GraphicsPipelineTemplateを返す。基準コードの一回record APIとの戻り値変更を曖昧にせず、その旧経路はCompileForRecordingへ改名する。既存の過去ADR本文は変更せず、GRAPHICS-0015のCompile戻り値と呼び出し順を本節で置き換える。

~~~diff
 namespace Lumyte.Graphics.RenderGraph
 {
-    public interface IRenderGraphLifetime : IDisposable
+    public interface IRenderGraphLifetime : IGraphicsLifetime
     {
-        void Validate();
+        // Validate/Disposeは下位契約を継承。
     }
     public sealed class RenderGraph
     {
-        public CompiledRenderGraph Compile(long frameId = 0, RenderGraphCaptureOptions? capture = null);
+        // default graphはGraphicsHost<ValueTuple>入力の再利用定義。outputはこのgraphのsymbolic値。
+        public GraphicsPipelineTemplate<GraphicsHost<ValueTuple>, O> Compile<O>(GraphicsValue<O> output);
+        public GraphicsValue<GraphicsPair<X, Y>> Pair<X, Y>(string name,
+            GraphicsValue<X> first, GraphicsValue<Y> second);
+        public GraphicsValue<X> First<X, Y>(string name, GraphicsValue<GraphicsPair<X, Y>> pair);
+        public GraphicsValue<Y> Second<X, Y>(string name, GraphicsValue<GraphicsPair<X, Y>> pair);
+        public GraphicsValue<GraphicsTexture> Value(RenderGraphTexture texture);
+        public GraphicsValue<GraphicsBuffer<T>> Value<T>(RenderGraphBuffer<T> buffer) where T : unmanaged;
+        public GraphicsValue<GraphicsShaderData<T>> Value<T>(RenderGraphShaderDataBuffer<T> buffer)
+            where T : struct, IShaderArguments;
+        // 実device/外部native所有物を持つ従来経路。one-shotでRecord/Submit/Waitはcaller管理。
+        public CompiledRenderGraph CompileForRecording(long frameId = 0, RenderGraphCaptureOptions? capture = null);
+        public void Retain(IGraphicsLifetime lifetime);
     }
+    public sealed class RenderGraph<A> : IDisposable
+    {
+        public RenderGraph(string name, GraphicsValueShape<A> inputShape, GraphicsPipelineBudget? budget = null);
+        public GraphicsValue<A> Input { get; }
+        public RenderGraphTexture AsTexture(GraphicsValue<GraphicsTexture> input);
+        public RenderGraphBuffer<T> AsBuffer<T>(GraphicsValue<GraphicsBuffer<T>> input) where T : unmanaged;
+        public RenderGraphShaderDataBuffer<T> AsShaderData<T>(GraphicsValue<GraphicsShaderData<T>> input)
+            where T : struct, IShaderArguments;
+        public RenderGraphTexture CreateTexture(TextureDesc description, string? name = null);
+        public RenderGraphTexture CreateTexture(GraphicsValue<GraphicsHost<TextureDesc>> description,
+            ulong maxDeviceBytes, string? name = null);
+        public RenderGraphBuffer<T> CreateBuffer<T>(BufferDesc<T> description, string? name = null) where T : unmanaged;
+        public RenderGraphPass AddPass(string name, Action<RenderGraphContext> record);
+        public GraphicsValue<GraphicsPair<X, Y>> Pair<X, Y>(string name,
+            GraphicsValue<X> first, GraphicsValue<Y> second);
+        public GraphicsValue<X> First<X, Y>(string name, GraphicsValue<GraphicsPair<X, Y>> pair);
+        public GraphicsValue<Y> Second<X, Y>(string name, GraphicsValue<GraphicsPair<X, Y>> pair);
+        public GraphicsValue<GraphicsTexture> Value(RenderGraphTexture texture);
+        public GraphicsValue<GraphicsBuffer<T>> Value<T>(RenderGraphBuffer<T> buffer) where T : unmanaged;
+        public GraphicsValue<GraphicsShaderData<T>> Value<T>(RenderGraphShaderDataBuffer<T> buffer)
+            where T : struct, IShaderArguments;
+        public GraphicsPipelineTemplate<A, O> Compile<O>(GraphicsValue<O> output);
+        public void Dispose();
+    }
+    public static class RenderGraphBuilderExtensions
+    {
+        public static GraphicsValue<O> AddRenderGraph<R, O>(this GraphicsPipelineBuilder<R> builder,
+            string name, RenderGraph graph, GraphicsValue<O> graphOutput,
+            GraphicsValue<GraphicsHost<ValueTuple>> input, GraphicsCondition condition = default);
+        public static GraphicsValue<O> AddRenderGraph<R, O>(this GraphicsPipelineTemplateBuilder<R> builder,
+            string name, RenderGraph graph, GraphicsValue<O> graphOutput,
+            GraphicsValue<GraphicsHost<ValueTuple>> input, GraphicsCondition condition = default);
+        public static GraphicsValue<O> AddRenderGraph<R, A, O>(this GraphicsPipelineBuilder<R> builder,
+            string name, RenderGraph<A> graph, GraphicsValue<O> graphOutput, GraphicsValue<A> input,
+            GraphicsCondition condition = default);
+        public static GraphicsValue<O> AddRenderGraph<R, A, O>(this GraphicsPipelineTemplateBuilder<R> builder,
+            string name, RenderGraph<A> graph, GraphicsValue<O> graphOutput, GraphicsValue<A> input,
+            GraphicsCondition condition = default);
+    }
     public sealed class CompiledRenderGraph
     {
+        public void Retain(IGraphicsLifetime lifetime);
+        // CompileForRecordingだけのowner。templateではなく共通CompiledGraphicsPlanへ委譲。
     }
 }
~~~

- **下位の構築口**: `RenderGraph<A>`は`GraphicsPipelineTemplateBuilder<A>`を所有し、Declarationsへresource/pass/useを型付きで追加する。上位のresource/pass wrapperはcommon symbolic portへのaliasであり、現在frameのallocationではない。RuntimeのGraphicsPassContext/encodersへ接続するときだけ、GraphicsTemplatePassContext.ResolveでそのInvokeのprivate remapを使う。
- **封印と再利用**: Compileは一回だけで、失敗後もgraphへの追記・再Compileを拒否する。返したtemplateを複数builderやhostで利用できるが、native device/frame資源は捕捉しない。raw native ImportTexture/Buffer、IRenderGraphLifetimeのlive所有移譲、実deviceやowner-bound extensionを含むgraphはtemplate Compileを拒否し、CompileForRecordingまたは各instance入力の明示importを選ぶ。
- **snapshot**: descriptor/schema/declared uses/edge/ownership factoryとcallback参照を確定し、原graphやmutableリストの後続更新を読まない。preparation/bindingはDeclarations.RetainFactoryのrecipeで保存し、GraphicsTemplateInstanceContext.Resolve/ResolvePass/CreateBindingsだけから現在Invokeのhandle/passとfresh domainを作る。factoryにGraph/Commandsや宣言追加口を渡さず、Compile後にpass/use解析をやり直すauthor callbackにはしない。CreateBindingsは現在passへattachした共通bindingを返し、返すlifetimeがIGraphicsPreparationならlive資源準備phaseで実行する。任意のdelegate captureをdeep cloneする保証ではない。captureの不変性と同期は作者が担い、GPU/owner操作をCompileへ隠さない。
- **AddRenderGraphの本体**: graph.Compile(graphOutput)で内部の一時templateを作り、builder.Invoke(name, temporaryTemplate, input, condition)を呼ぶ。Invokeがprivate payloadをpinした後に一時facadeをDisposeする。明示的に作成済みのtemplateを受けるAddRenderGraphは公開しない。下位assemblyにRenderGraph型や依存を加えず、共通template pinとtransactionの一箇所を使う。
- **実行時合流**: 定義DAGとsymbolic useの解析を再利用し、instanceの実descriptor・culling・hazard/barrier・allocationは展開後の全体を一度だけ計画する。preparation、pass-default shader lookup、owner/diagnostic identityも呼び出しごとにfreshで、一つのcompiled graphを繰り返しRecordしない。
- **旧経路と診断**: source利用者は従来のgraph.Compile()/plan.Recordをgraph.CompileForRecording()/plan.Recordへ変更する。one-shot/完了後Dispose/失敗後retryの責任は維持する。template Compile時のdefinition identityとinstance実行のGraphId/RunId/FrameIdは分け、IRenderGraphObserver等は下位のdetachedなinstance通知へ上位adapterで対応付ける。compile済みnative planの所有権をtemplateや別modeへ移さない。

下位Graphics.Pipelinesで使う既存型のusingはSystem、System.Collections.Generic、System.Threading、System.Threading.Tasks、Lumyte.Pipelines、Lumyte.Graphics.Abstractions、Lumyte.Graphics.Hostingとする。RenderGraphのusing・型参照は上位adapterの節だけで使う。dispatcherは既存SynchronizationContextまたはExecution固定ownerのアプリ側adapterを借用し、新thread/ThreadPool/GPU queueを作らない。

## 検討した代替案

- **Graphics builderをRenderGraphへloweringする**: 現在の実装を直接使いやすいが、共通基盤が上位pass DSLへ依存して資源計画とtyped値を二重に結び直す。計画と実行の責任をGraphics.Pipelinesへ移し、RenderGraphをその利用側にする。
- **汎用CoreにGraphics builderを置く**: CPU-only利用者へdevice、native資源とqueue寿命を持ち込む。Graphics依存は専用assemblyに閉じる。
- **CPU handlerの完了をGPU stage完了にする**: command記録やSubmitが終わってもGPUは利用中である。IR loweringの終了と実submissionの終了を分ける。
- **CompiledRenderGraphをtemplateとして再利用する**: commandとallocationを持つ一回record ownerを共有し、別入力や世代と混ざる。不変定義からfreshな共通planを生成する。
- **GPU結果を自動mapしてCPU分岐へ渡す**: 同期点と転送を型の背後へ隠す。readback型と別programの境界を明示する。
- **独自scheduler・fence・queueを作る**: owner配送とdevice backendの完了を二重化する。借用dispatcherと既存submission/retirementを利用する。

## 結果と影響

利用者はGraphics処理をtypedなStage/Invokeで構成し、templateを複数の入力へ再利用できる。型付きbuilderとRenderGraphは同じ下位の計画・資源・完了ownerを使う。Core/Abstractionsの操作契約は維持し、RenderGraphは独立compiler/allocatorを持たない上位宣言・template compilerとなり、templateを直接渡すInvokeと、RenderGraphの内部template化を隠すAddRenderGraphを分ける。

新しいGraphics builderとhost/lease契約は提案であり、実装済みや性能改善・画素互換を保証しない。単一queue・allocation全体のhazard追跡を継続し、型付きprogramへのmanual Record/Submitの追加口、graph間のglobal alias最適化、複数queue、GPU条件からCPUへの同一実行内の再計画はこの判断に含めない。

受け入れ条件は、Pipelinesのassembly/公開型にRenderGraph参照がないこと、逆向きProjectReferenceと公開Invokeとgraph専用AddRenderGraphで接続できること、AddRenderGraphにtemplate引数のoverloadがないこと、Compile結果が共通template型でRecord/Submit状態を持たないこと、raw graph overloadのCompileが一回であること、再帰Pair入力と複数出力の射影・default/foreign/未選択projectionを検査すること、template破棄後の既存pinと二回Invoke/返り値再利用の差を確認すること、before/afterと上位RenderGraph宣言のclearを同じanalytic画素で比較すること、buffer upload/copy/readbackの型と値、format/usage/schema/ABI/default/foreign/epoch不一致、hostとdevice/readbackの誤配線、共通planのCreateTexture→次段DescribeTexture、RenderGraph alias往復、同名foreign plan handle拒否、device入力templateの同一graph内Invokeとhost登録拒否、入れ子・共有producer・identity・条件false時の未使用副作用とAny合流を検証することである。live資源確保→preparation→最初のcommandの順序、culled/foreign passと未宣言resourceの解決拒否、型付きbindingのrange/physical closure/owner domainの一致、Build/Invoke中のstage生成とGPU操作が0回であること、実行・出力・取消・完了sourceが複数instanceで混ざらないことも確認する。

所有権では、Record/Finish失敗、Submit直前・直後例外、wait取消、device loss/退役未確定、出力pin保持中のResult/program/binding閉鎖、stage/lease解放の一回失敗、外部graph Aのwrite後に別leaseを使うBのread、二つのalias leaseの同時利用を注入し、owner・予約が残って再試行で一度だけ返ることを確認する。CompileForRecordingのlegacy経路とAddRenderGraph/template/typed stageの共通IRが直接宣言とpass/use/output/barrierで一致し、compiler/allocator/ownerが一つであることも確認する。source reviewや署名検査だけを実GPU完了の証明にせず、backendごとの実submission・readbackと実際のowner dispatcherで確認する。

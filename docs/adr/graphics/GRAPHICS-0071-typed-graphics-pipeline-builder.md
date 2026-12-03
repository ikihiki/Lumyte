# ADR-GRAPHICS-0071: 型付きGraphics builderと再利用templateをRenderGraphへ接続する

- 状態: 提案
- 日付: 2026-12-03
- 基準コミット: `630ef5157a353644574d5199d295f2a275d18b23`

## 背景

GPU処理を型付きの値として接続する利用者は、入力の差し替え、処理定義の再利用、資源のread/write宣言、GPU完了までの保持をまとめて構築したい。基準コードのRenderGraphはpassと資源の計画を扱うが、型付きの処理定義とtemplateの入力・出力を結ぶGraphics専用builderではない。

[CORE-0010のCPU構築とtemplate](../core/CORE-0010-cpu-pipeline-execution-builder.md#テンプレートによる定義の再利用)、[GRAPHICS-0015の計画と所有権](GRAPHICS-0015-render-graph.md)、[GRAPHICS-0016の世代leaseと退役](GRAPHICS-0016-device-di-and-loss-recovery.md)を継続する。比較する実装は基準コミットのsrc/Core/Lumyte.Pipelines/PipelineTemplate.cs、src/Graphics/Lumyte.Graphics.RenderGraph/RenderGraph.cs・CompiledRenderGraph.cs、src/Graphics/Lumyte.Graphics.Abstractions/IGraphicsSubmission.csである。

## 決定

Graphics専用の型付きbuilderとtemplateをLumyte.Graphics.Pipelinesへ置き、instanceごとの処理を一つの既存RenderGraphへloweringする。定義・host値・device資源・GPU完了を別の境界とし、既存の単一queue、barrier、culling、submissionとdevice退役を利用する。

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

### CPU版との共通点とGraphics固有の責務

定義の構築、typedな接続、共有producer、Branch/Merge、templateと一回実行programの区別はCPU版と揃える。Graphics固有の配送先や資源を汎用Coreへ持ち込まず、CPU用moduleへGPU commandを偽装登録しない。

- **型と実行場所**: `GraphicsHost<T>`はCPUで利用できる借用値、GraphicsTexture・`GraphicsBuffer<T>`・`GraphicsShaderData<T>`はそのinstanceに属するdevice上の論理資源を表す。`GraphicsReadback<T>`はGPU完了後に解決する読み戻し結果で、`GraphicsHost<T>`としてlowering中に読めない。
- **処理の終了**: stageのLowerが返すのは論理出力とpass宣言が揃ったという意味であり、shader・copy・GPU計算の完了ではない。programの成功は実submission完了と必要なreadbackのmap/copy/unmap完了後にだけ公開する。
- **処理範囲**: このbuilderはoffscreenの単一queue処理を所有する。Acquire/Present、外部commandへのRecord、任意の既存graphへの部分append、複数queueは新しい公開口に含めない。既存の低水準RenderGraph/APIは残し、完成した出力をlease付きで別graphへimportして接続する。surface frameへ直接記録する契約ではなく、画面提示のAcquire/Wait/Signal/Presentはその既存経路の呼び出し側が所有する。
- **CPU処理**: HostStageは短い同期の入力射影・条件計算だけを行う。長いCPU仕事や非同期I/Oは既存CPU builder等で完了させた入力を渡す。GPU上のboolでHostのBranchを動かす隠れたreadback・同期は導入しない。

### 定義からGPU完了までの順序

~~~text
GraphicsPipelineBuilder.Stage / HostStage / Branch / Merge / Invoke
 → Build: 型・所属・DAG・有限予算とstage解析snapshotを確定
 → CompiledGraphicsPipeline（未実行、一回だけclaim）
 → ExecuteAsync(host, input)
 → host枠・入力/shape検査 → Ready device世代lease取得
 → owner上でstage生成・Lower → fresh RenderGraph.Compile
 → owner上でcommand作成・Record・Finish
 → host所有台帳へ登録してからqueue.Submit
 → 実submission完了 → readbackのmap/copy/unmap
 → Resultを公開 → Result/出力leaseの返却 → owner上で後始末
~~~

- **Build**: device取得、GPU資源確保、stage生成、Lower、user handler評価、Record、Submitを行わない。stage定義のAnalyzeは純粋で、不変shape・上限・shader ABI等の安定metadataだけを返す。返されたarrayやdescriptorもsnapshotし、後からdefinitionを書き換えてprogramを変更しない。
- **Executeの入力**: TInputの参照先は借用で、消費または必要なcopyが終わるまで呼び出し側が内容を維持する。ReadOnlyMemoryは参照先の不変性を保証しない。input・slot・handle・stage instance・取消・完了sourceをtemplateに保存しない。
- **Lower**: selected stageをowner上で生成し、instance固有のcontextを通して既存RenderGraphへpassを宣言する。返したencoderはcallback内でEndする。Lowerやrecord callbackからFinish/Submit/Waitを呼ばず、stageごとの独立submissionを作らない。下流のGPU値は同じgraph内のhandleとして配線する。
- **全体の計画**: 論理DAGの順序には既存PipelineTemplate/CompiledPipelinePlanの制御を再利用できるが、その終了通知はloweringの終了に限定する。実GPU資源のRAW/WAR/WAW、state/scope、output root、外部write、副作用とcullingは一つのRenderGraphが扱う。CPU側の依存辺だけでGPU barrierを省略しない。
- **失敗したlowering**: instance専用graphなので呼び出し側の既存graphを部分更新しない。未公開のstage・graph・leaseと予約をhost台帳に残し、後始末の成功まで所有する。入力資源を借りただけで自動Disposeしない。

### typedな値、stage作者と資源宣言

`GraphicsValue<T>`はbuilderに属するsymbolic handleである。Pairは別producerの値を型付きで合流し、二入力HostStageはhost値だけを受ける。Lower中のTは検証済みshapeに従ったinstance固有の値となり、device値からnative allocationを直接取り出す口は持たない。

- **shape**: 許可する構造は`GraphicsHost<T>`、GraphicsTexture、`GraphicsBuffer<T>`、`GraphicsShaderData<T>`、`GraphicsReadback<T>`と、それらを組み合わせた`GraphicsPair<A,B>`である。GraphicsShapesが発行するsealedな`GraphicsValueShape<T>`で構造を記述し、外部の自己申告flagや型名だけでtrusted shapeとして受け入れない。pairは再帰的にdevice/readback区分を保つ。
- **opaqueなhost値**: `GraphicsHost<T>`内の任意のmanaged参照をreflectionでGPU資源として列挙しない。その値に隠したdevice操作やbindingは宣言済みGPU利用とは認めず、device資源は明示的なimportとdevice shapeへ移す。HostStageへdevice値・readback値を直接渡す利用は型で分けるが、任意のdelegateをsandbox化する保証ではない。
- **資源の検査**: textureのformat/usage/mip/layer、bufferの要素型・count・stride・usage、shader-dataのIShaderArgumentsと転送metadata、device identity/epoch、初期化とinitial/final scopeをlowering時にも検査する。入力依存のサイズ・上限・backend capabilityをAnalyzeの再利用で省略しない。
- **作者の接続口**: stage definitionは型付きAnalyzeとCreateを持ち、作成済みstageのLowerにはGraphicsLoweringContextを渡す。このcontextのGraphは既存RenderGraphであり、現在instance/owner/phaseの間だけ有効とする。WrapTexture/WrapBuffer/WrapShaderDataはそのgraphのhandleだけを包み、別instance・default・失効したhandleを拒否する。逆向きのGetTextureHandle/GetBufferHandle/GetShaderDataHandleも同じ所属・instance/owner/phase・失効検査を行い、入力device値をnative allocationではなく既存graph handleへ解決する。GetTextureDescriptionはgraphが保持する実descriptorのsnapshotを返す。この接続には既存の公開口だけでは足りないため、RenderGraphへ提案するValidateResource/DescribeTextureを追加する。内部Owner/Allocationやprivate descriptorを外部assemblyから暗黙参照せず、friend assemblyも増やさない。record callbackには既存RenderGraphContextを使う。
- **宣言と保持**: 外部importの所有leaseは先にgraph.Retainへ成功移譲してから準備を続ける。移譲前の失敗はcallerの所有、成功後の失敗はgraphまたはhost台帳の所有とし、return後のfallible cleanupでownerが消えないようにする。UseTexture/UseBuffer、shader引数の実参照先、選択argument table全体が物理bindする資源、index/indirect/copy先も含めて宣言・保持する。semanticな読み取りだけでphysical bindingのstate/alias/lifetimeを決めない。
- **culling**: 未選択の呼び出しは全内部handler/Lowerを抑止する。選択済みの定義は検証対象に残し、純粋な未使用GPU passはRenderGraphの既存規則で除去できる。外部writeやKeepAliveを必要なものまで一括してpure扱いしない。選ばれた出力shapeから到達する全資源をoutput rootへ登録する。

### 外部stage作者の入力handle利用例

以下は提案APIのcustom stageを外部assemblyに置く例である。usingはSystem、Lumyte.Graphics.Abstractions、Lumyte.Graphics.RenderGraph、Lumyte.Graphics.Pipelinesとする。入力textureのdescriptorを検査し、同じgraphへcopy passを追加する。実GPU命令は基準コードのCopyTextureとRenderGraphContextを使い、native allocationはLower中に取得しない。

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
        TextureDesc desc = context.GetTextureDescription(input);
        if (desc.Format != TextureFormat.Rgba8Unorm || desc.MipLevels != 1 || desc.ArrayLayers != 1
            || checked((ulong)desc.Width * desc.Height * 4) > maxBytes)
            throw new NotSupportedException("Expected a bounded single-layer RGBA8 texture.");
        RenderGraphTexture source = context.GetTextureHandle(input);
        RenderGraphTexture output = context.Graph.CreateTexture(desc with
        {
            Usage = TextureUsage.CopyDestination | TextureUsage.CopySource | TextureUsage.Sampled,
        }, "copy-output");
        context.Graph.AddPass("copy", pass => pass.Commands.CopyTexture(
            new TextureCopyRegion { Texture = pass.GetTexture(source), Width = desc.Width, Height = desc.Height },
            new TextureCopyRegion { Texture = pass.GetTexture(output), Width = desc.Width, Height = desc.Height }))
            .UseTexture(source, TextureState.CopySource, new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead))
            .UseTexture(output, TextureState.CopyDestination, new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite), discard: true);
        return context.WrapTexture(output);
    }
    public void Dispose() { } // allocation/viewの所有はこのstageではなくgraph側。
}
~~~

通常builderではStage("copy", upstream, new CopyTextureDefinition(16384))で接続する。先のClear例へ接続する場合は入力TextureDescのUsageにもCopySourceを加える。入力のCopySource usageは既存RenderGraphのuse検査でも確認し、不一致をimplicit変換で補わない。default/別instanceの入力はGetTextureHandle/GetTextureDescriptionで、任意の別graph handleはWrapで拒否する。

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

- **予約の順序**: hostのframe数、template bindingのMaxInstances、logical node/edge/control、pass/resource数、CPU snapshotとdevice資源のdescriptor由来byte量を、該当する成長・確保より前に予約する。共有allocationはownerごとに一度、呼び出しの仕事量は各回に計上する。Analyzeが申告するselected stageの上限をCreate/Lower前に予約し、builtin stageは実descriptorも確保前に検査する。custom stageは上限内で宣言し、callback内の未申告native確保を行わない契約を負う。この境界は任意の作者コードのsandboxではなく、native driverの非公開overheadや未申告動作を含む物理VRAM上限とは主張しない。
- **MaxInstances**: 既定1、正値だけを受け入れ登録時にsnapshotする。未実行programも枠を保持する。生成失敗は追加予約を戻し、空きを待ちながらownerを占有するbusy loopはしない。成功した実行では枠の保持先をResultの共有ownerへ移し、program.Disposeだけで枠を返さない。最後の出力leaseとResult、GPU利用、後始末が全て終了してから一度だけ返す。hostのmaxFramesは実行を開始したframeから結果・退役までの全体枠であり、bindingの作成済みprogram数とは別に検査する。host全体の既定枠も1なので、複数frameを同時に保持する場合はhost側の上限も明示的に増やす。
- **取消前後**: claim後の取消・受付拒否・失敗もそのprogramの一回実行権を消費する。submit前なら新しい仕事を抑止して準備物を返す。submit受理後は待機の取消をGPU完了に読み替えず、実完了または安全な退役まで保持してから取消を通知する。呼び出し側tokenで待機wrapperだけを中断してownerを手放さない。
- **送信のtransaction**: Record/Finishを終えたplan・command・device leaseをhost台帳へ置いてからSubmitする。Submit例外に未送信の保証がない場合はSubmissionUnknownとして保持する。実際の完了、未送信の確証、または当該旧deviceの安全な退役以外で資源を解放しない。commandのDisposeやsubmissionのDisposeを送信されなかった証拠にしない。
- **device loss**: loss通知とretirement完了は別である。同じraw device/epochでIGraphicDevice.WaitForRetirementAsyncまたはserviceの旧epoch退役を確認し、新しいReady世代へ参照を読み替えない。確定できなければ失敗を返してUnretiredCountと台帳を残し、host.RetireAsyncで再試行する。healthなdeviceで確認不能な送信をタイムアウトだけで破棄しない。
- **公開と後始末**: GPU完了後のreadbackと準備専用一時物の解放など、発行前のfallible処理に成功してからResultへownerを移す。生成したstageと出力に必要な資源ownerはResultの共有ownerへ保持し、出力pinより先にDisposeしない。stage instanceはprivateなIRenderGraphLifetime adapterでgraphへ一度だけ移譲し、移譲前の失敗だけhost台帳が所有する。graphへ移譲した同じstageをhostから重ねてDisposeせず、planのview/allocationと依存するstage/外部ownerを正しい逆依存順で返す。失敗した後始末はhost側に保持し、同じ解放を二重実行せず未解放部分だけを再試行する。host.DisposeAsyncは生存program/frame/result/出力pin/退役待ちがあれば拒否し、新しいworkerや無期限待機を隠して追加しない。device serviceとdispatcher自体は借用のままにする。

### 出力、readbackと既存RenderGraphへの受け渡し

成功ResultはGPU実完了を経た出力を所有し、native資源を使う利用者へ独立したGraphicsOutputLeaseを発行する。

- **出力pin**: Result.DisposeAsyncは新規RetainOutputsを閉じて自己参照を返す。先に取得したleaseは有効なままとし、最後の参照まで元plan・view・allocation・stage所有物と容量を保持する。GetTexture等の戻り値はそのleaseからの借用であり、別submissionで使うならその実完了までleaseを保持する。
- **別graph**: owner上で取得した出力allocationを既存graphへImportし、そのgraph.Retainへ専用のleaseを成功移譲する。これらのgetterは元producer完了時のsnapshotだけであり、現在のallocation状態を照会・追跡するAPIではない。最初の外部利用かつ途中の利用がない場合だけ、このsnapshotをinitial state/scopeに使える。元Resultを閉じても移譲済みpinは残る。これはresource importであり、古いCompiledRenderGraphのcallbackを一つのopaque passとして再実行する機構ではない。
- **外部aliasと状態**: 同じoutputの複数leaseは同一allocationをaliasする。callerはlease間・graph間の利用順、writeの排他とread/write hazardをまとめて所有し、単一queueだから自動同期されると考えない。外部graph Aが書いた後にgraph Bへ渡す場合は、Aの成功済みCompiledRenderGraph.GetFinalTextureState/GetFinalScopeをcallerの直列化した状態台帳へ反映し、その更新値でBへimportする。元producer snapshotへ巻き戻さない。並行利用では共通の宣言済み計画へまとめるか、明示的な順序と最終state/scopeの復元を保証する。leaseは寿命pinであり、cross-graph state trackerや排他lockではない。
- **readback**: `GraphicsReadback<T>`はcopy先とpost-completion map/copy/unmapを表す。Result.Readbackはmanaged snapshotだけを返す。GPU bufferをHostStageへ渡すimplicit mapや、lowering中にGPU futureを読む口を持たない。readback後のCPU値を入力とする次の処理は別の一回実行programに渡す。
- **thread**: Lower/Record/Submit、native view/資源の操作と最終解放はdispatcherが確認するownerで行う。submission待機はそのthreadを同期blockしない。Result/leaseのDisposeAsyncはownerへの配送を待つが新しいGPU完了待ちは開始しない。IRenderGraphLifetime.Disposeはowner accessと既知の外部GPU利用終了を要求し、違反時はownerを保持して例外にする。

### 公開API差分

比較元は冒頭のmain固定SHAである。追加先はsrc/Graphics/Lumyte.Graphics.Pipelinesで、Pipelines・Graphics.Abstractions・RenderGraph・Hostingに依存する。Core/Execution/Abstractionsの既存公開APIは変更しない。以下は提案する主要な宣言であり、既存実装ではない。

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
+        public Lumyte.Graphics.RenderGraph.RenderGraph Graph { get; } // current instance/owner/phaseだけ。
+        public RenderGraphTexture GetTextureHandle(GraphicsTexture value);
+        public RenderGraphBuffer<T> GetBufferHandle<T>(GraphicsBuffer<T> value) where T : unmanaged;
+        public RenderGraphShaderDataBuffer<T> GetShaderDataHandle<T>(GraphicsShaderData<T> value)
+            where T : struct, IShaderArguments;
+        public TextureDesc GetTextureDescription(GraphicsTexture value);
+        public GraphicsTexture WrapTexture(RenderGraphTexture texture);
+        public GraphicsBuffer<T> WrapBuffer<T>(RenderGraphBuffer<T> buffer) where T : unmanaged;
+        public GraphicsShaderData<T> WrapShaderData<T>(RenderGraphShaderDataBuffer<T> buffer)
+            where T : struct, IShaderArguments;
+        public GraphicsReadback<T> Readback<T>(GraphicsBuffer<T> source, ulong maxElements)
+            where T : unmanaged;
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
+        public GraphicsBranch Branch(string name, GraphicsValue<GraphicsHost<bool>> decision);
+        public GraphicsValue<T> Merge<T>(string name, GraphicsValue<T> left, GraphicsValue<T> right);
+        public GraphicsValue<O> Invoke<A, O>(string name, GraphicsPipelineTemplate<A, O> template,
+            GraphicsValue<A> input, GraphicsCondition condition = default);
+        public CompiledGraphicsPipeline<TInput, O> Build<O>(GraphicsValue<O> output);
+        public void Dispose();
+    }
+    public sealed class GraphicsPipelineTemplateBuilder<TInput> : IDisposable
+    {
+        public GraphicsPipelineTemplateBuilder(string name, GraphicsValueShape<TInput> inputShape,
+            GraphicsPipelineBudget? budget = null);
+        public GraphicsValue<TInput> Input { get; }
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
+    public sealed class GraphicsOutputLease : IRenderGraphLifetime, IAsyncDisposable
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

RenderGraphへの追加は、他assemblyが同じ検査経路を使うための読み取り専用bridgeだけとする。

~~~diff
 namespace Lumyte.Graphics.RenderGraph
 {
     public sealed class RenderGraph
     {
+        // このbuilding graphの実handle identityを検査。default/foreign/closed/faultedを拒否。
+        public void ValidateResource(RenderGraphResource resource);
+        // 上記検査後に、import/temporary共通の実descriptor snapshotを返す。native確保なし。
+        public TextureDesc DescribeTexture(RenderGraphTexture texture);
     }
 }
~~~

DescribeTextureはRenderGraphTexture内部のprivate descriptorまたはimport済みallocationの公開属性からsnapshotを作る内部実装を追加する。ValidateResourceは既存のgraph所属検査へ接続し、名前一致だけでは認めない。GraphicsLoweringContextのGet/Wrapはこの公開bridgeに加えcurrent instance/owner/phaseを検査する。これは新規追加APIであり、基準実装ですでに利用可能とは扱わない。

namespace内で使う既存型のusingはSystem、System.Threading、System.Threading.Tasks、Lumyte.Pipelines、Lumyte.Graphics.Abstractions、Lumyte.Graphics.RenderGraph、Lumyte.Graphics.Hostingとする。dispatcherは既存のSynchronizationContextまたはExecutionの固定ownerへのアプリ側adapterで実装し、新thread/ThreadPoolや別GPU queueを作らない。定義のBuild、Stage解析、InvokeはCPU上の構築処理で、dispatcherやdevice serviceの初期化を隠して呼ばない。

## 検討した代替案

- **既存RenderGraphだけを手書きする**: 最小の制御で現在の全機能を使えるが、型付きのdefinition/template、入力差し替えと出力leaseを利用側で毎回構成する。低水準APIは残し、typed frontendだけを追加する。
- **汎用CoreにGraphics builderを置く**: CPU-only利用者へdevice、native資源とqueue寿命を持ち込む。Graphics依存は専用assemblyに閉じる。
- **CPU handlerの完了をGPU stage完了にする**: command記録やSubmitが終わってもGPUは利用中である。IR loweringの終了と実submissionの終了を分ける。
- **CompiledRenderGraphをtemplateとして再利用する**: commandとallocationを持つ一回record ownerを共有し、別入力や世代と混ざる。不変定義からfresh graphを生成する。
- **GPU結果を自動mapしてCPU分岐へ渡す**: 同期点と転送を型の背後へ隠す。readback型と別programの境界を明示する。
- **独自scheduler・fence・queueを作る**: owner配送とdevice backendの完了を二重化する。借用dispatcherと既存submission/retirementを利用する。

## 結果と影響

利用者はGraphics処理をtypedなStage/Invokeで構成し、templateを複数の入力へ再利用できる。builderの型付き配線とRenderGraphの資源計画、GPU完了と結果leaseの責任を分け、Coreと既存低水準Graphicsの操作契約は維持し、RenderGraphに検査・descriptor取得だけの追加APIを設ける。

新しいGraphics builderとhost/lease契約は提案であり、実装済みや性能改善・画素互換を保証しない。単一queue・allocation全体のhazard追跡を継続し、manual Record/Submitの追加口、graph間のglobal alias最適化、複数queue、GPU条件からCPUへの同一実行内の再計画はこの判断に含めない。

受け入れ条件は、before/afterのclearを同じanalytic画素で比較すること、buffer upload/copy/readbackの型と値、format/usage/schema/ABI/default/foreign/epoch不一致、hostとdevice/readbackの誤配線、custom stageのCreateTexture→Wrap→次段GetTextureDescription、同名foreign graph handleの拒否、device入力templateの同一graph内Invokeとhost登録拒否、入れ子・共有producer・identity・条件false時の未使用副作用とAny合流を検証することである。Build/Invoke中のstage生成とGPU操作が0回であること、実行・出力・取消・完了sourceが複数instanceで混ざらないことも確認する。

所有権では、Record/Finish失敗、Submit直前・直後例外、wait取消、device loss/退役未確定、出力pin保持中のResult/program/binding閉鎖、stage/lease解放の一回失敗、外部graph Aのwrite後に別leaseを使うBのread、二つのalias leaseの同時利用を注入し、owner・予約が残って再試行で一度だけ返ることを確認する。source reviewや署名検査だけを実GPU完了の証明にせず、backendごとの実submission・readbackと実際のowner dispatcherで確認する。

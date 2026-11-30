# ADR-GRAPHICS-0067: RenderGraph宣言を共通Pipeline計画へ変換する

- 状態: 採用
- 日付: 2026-11-29
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`
- 変更関係: 一部変更
- 変更元: [GRAPHICS-0015](GRAPHICS-0015-render-graph.md#決定)の責務と実装範囲・実用版の所有権とculling。
- 変更対象: Graphの独立準備を同frameの共通計画への宣言へ変更する。
- 継続する判断: 宣言依存、barrier、生存判定、明示送信と完了までの保持。

## 背景

RenderGraphを直接組む利用者は、画像効果や型付き部品と同じ資源を使う場合にも、Graph固有の準備と寿命を接続する必要がある。基準コミットの src/Graphics/Lumyte.Graphics.RenderGraph/RenderGraph.cs は独立builderとCompile、CompiledRenderGraph.cs はRecordを公開し、GraphShaderResourceOwner.cs がlive passのtableを準備する。

src/Graphics/Lumyte.Graphics.RenderGraph/IRenderGraphLifetime.cs のValidate/DisposeとRenderGraph.Retainは外部ownerをcompiled planへ移す。効果の src/Graphics/Lumyte.Graphics.ImageEffects/ImageEffectDefinition.cs のAppendPassesは既に親Graphへ展開するため、nested Graphの廃止を目的とする変更ではない。

## 決定

RenderGraphを同じGraphicsPipelineBuilderの宣言viewとし、共通Pipeline計画へ直接変換する。IPipelineDefinitionの作成を強制せず、Graph直書きとtyped構築を同じ宣言IRへ合流させる。

### 利用者の変更前・変更後

同じ画像へぼかしを適用する操作を、共通frameへ宣言する形へ変える。

- **比較元**: 変更前は基準コードの実在API、変更後は本ADRが追加・変更するAPIである。
- **省略**: 初期化済みdevice・入力画像・shader・予算、GraphicsExecutionModuleのExecutionRuntimeへの登録、開始とowner phaseのpumpを省略する。

変更前はRenderGraphへ効果を展開し、callback記録中に一時資源と参照を準備する。送信と完了待機は利用側が行う。

~~~csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.ImageEffects;

EffectImage output = parent.AppendGaussianBlur(source, 3, 3);
parent.MarkOutput(output.Texture);
using var plan = parent.Compile();
using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
plan.Record(commands);
commands.Finish();
using IGraphicsSubmission submitted = device.Queue.Submit([commands]);
await submitted.WaitAsync();
// GPU完了後、commands、planの順で解放する。
~~~

利用者は、このframe内だけで使う画像には次のExportとExecuteを使う。次frameへ画像を残す場合は、Export後・Compile前にframe.ReserveImageExportで出力を予約し、成功後にAcquireUseで独立使用権を取得する。どちらも同じframeへ全componentを宣言し、共通compileと区間ごとのprepareを行う。

- **Record**: 資源確保と登録をしない。
- **ExecuteAsync**: 利用側が明示的に呼び、記録・送信・実完了待機を引き受けさせる。

~~~csharp
using Lumyte.Graphics.Planning;
using Lumyte.Graphics.RenderGraph;
using Lumyte.Graphics.ImageEffects;

var session = new GraphicsDeviceSession(graphicsOwner, device, graphicsBudget);
var frame = session.CreateBuilder(pipelineBudget, new("core.unit", 1, "unit", 1, 0));
var graph = frame.AsRenderGraph(); // 同じframe.Planを使う上位APIのview。
PlanImage input = graph.ImportImage(sourceView, sourceUseLease, sourceDescription,
    sourceState, sourceContentVersion);
PlanImage output = graph.AppendEffect(new GaussianBlurEffect(3, 3), input);
graph.Export(output);
var executable = await frame.CompileAsync(ct);
using var preparedRun = await executable.PrepareAsync(ct);
using var completed = await executable.ExecuteAsync(preparedRun, ct); // 実行→実GPU完了→必要command退役。
completed.Dispose();
preparedRun.Dispose();
await executable.RetireAsync();
frame.Dispose(); // Compile成功後は非所有。回収はplanが担当。
await session.RetireAsync();
~~~

次frameへ保持する場合は、上例のgraph.Export(output)からsession.RetireAsyncまでを次の経路へ置き換える。予約とuseは、取得成功直後にアプリの回収台帳へ登録する。

~~~csharp
graph.Export(output); // replacementでもroot宣言を保持する。
GraphicsImageExportReservation reservation = frame.ReserveImageExport(output);
var executable = await frame.CompileAsync(ct);
using var preparedRun = await executable.PrepareAsync(ct);
using var completed = await executable.ExecuteAsync(preparedRun, ct); // 予約出力を保持したまま、最終producerとGPU完了を確認する。
GraphicsImageExportUseLease use = reservation.AcquireUse();
// 次frameの消費側へ独立使用権を渡す。未完了・失敗・取消しではAcquireUseは拒否する。
completed.Dispose();
preparedRun.Dispose();
// 消費側へuseを渡し、最後のuse/予約返却後だけplan/frameを退役する。
~~~

消費側batchのAcquireImage(use)が成功した時点でuseの返却責任をbatchへ移す。移管失敗時や未移管のuseはアプリが保持し、安全な退役条件の下でRetireAsyncして返す。消費側の実GPU完了・必要なsurface release・command退役後に移管済useを返却し、最後にreservation.RetireAsync、session.RetireAsyncの順で回収する。frame退役後も予約とuseの保持予算は残り、最後の独立使用権が返るまで画像を解放しない。

実行・待機・返却の失敗ではownerを台帳へ残す。sessionのdrain、または信頼されたdevice世代退役の証明に基づく回収が完了する前に、予約破棄や強制DisposeでGPU使用の完了を代用しない。

借用画像とGPU仕事の寿命は、独立使用leaseとsessionの退役契約で管理する。

- **借用**: sourceUseLeaseは独立した使用権であり、allocation自体の所有権ではない。sourceStateは提供者が確定したInteropState（incoming stage/access/layout・initialized）、sourceContentVersionはその使用権に束縛した内容versionであり、viewだけから推測しない。
- **失敗・待機取消し**: sessionが実行と未回収ownerを保持する。利用側は状態を確認し、DrainAsyncまたは信頼されたdevice世代退役後の回収へ進む。
- **同期Dispose**: 暗黙待機せず、使用中・隔離中の解放を拒否する。

型付き部品として構成する場合も、ぼかしのGPU実装は同じである。型付きdevice値は配置とproducer依存を表し、CPUから画素を読めるという意味ではない。

~~~csharp
using Lumyte.Pipelines;
using Lumyte.Graphics.Planning;
using Lumyte.Graphics.ImageEffects;

var g = new PipelineTemplateBuilder<IGraphicsStageContext, Device<ImageSchema>>(pipelineBudget, inputDescription);
var blurred = g.Input.Then(Effects.Stage(new GaussianBlurEffect(3, 3)));
var template = g.Build(blurred);
var value = graph.Invoke(template, graph.ImageValue(input));
PlanImage output = graph.Image(value);
// Export後の共通plan.ExecuteAsyncは上と同じ。毎回新しいframeを取得する。
~~~

Graph経由とtyped構築で、同じ効果定義を共有する。

- **例の関係**: 上の二例は同じ目的の別構築であり、同じ入力を二回実行する指定ではない。
- **共通実装**: AppendEffectとEffects.Stageから同じLowerを宣言し、入口ごとにAppendPassesとEncodeを実装しない。

二画像を合成する作者は、Graphと型付きPipelineの双方でsource、backdropの順に二入力を渡す。アダプターは既存CompositeのROI、色空間、alphaと合成modeの意味を保ち、同じAnalyzeとLowerを一回ずつ使う。基底ImageEffectDefinitionを受ける単項overloadは作らない。

~~~csharp
// 変更前（基準コミット）：
EffectImage before = parent.AppendComposite(source, backdrop, mode);
// 変更後（別構築例。source/backdropは同graphのPlanImage）：
PlanImage after = graph.AppendEffect(new CompositeEffect(mode), source, backdrop);
// typedSource/typedBackdropは同じPipelineBuilderのDevice<ImageSchema> port。
var combined = g.Stage(Effects.Stage(new CompositeEffect(mode)), typedSource, typedBackdrop);
// typedSource.Then(Effects.Stage(new CompositeEffect(mode))); // コンパイル不可：二入力Stage。
~~~

### RenderGraphを直書きした場合の変換

RenderGraphの資源とpassを共通宣言へ写し、Graph自体を一つの不透明な実行nodeにはしない。

- **変更前の入口**: 基準コミットの src/Graphics/Lumyte.Graphics.RenderGraph/RenderGraph.cs のAddPassとCompile、CompiledRenderGraph.cs のRecordを使う。CompileはGPU allocationを行わないが、旧Recordは記録だけでなく一時資源と参照の準備も引き受ける。
- **変換時に残す情報**: resourceの同一性、version、read/write範囲、実行stage、access、texture layout、明示依存、観測出力をそのまま共通計画へ渡す。
- **callbackの置換**: 生command callbackが後から宣言を増やす形を、Compileが検査できるstructured copy/draw/dispatchへ置き換える。
- **準備・記録**: Lower後に共通Prepareが確保とbindingを行い、Recordは準備済み操作だけを記録する。Graph専用のallocator/table/Submitは持たない。

変更前のcopy宣言は、同じgraphにある4要素以上のsourceとreadback用destinationを使用する。

~~~csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.RenderGraph;

parent.AddPass("copy", context =>
    context.Commands.CopyBuffer(
        context.GetBuffer(source).SliceElements(0, 4),
        context.GetBuffer(destination).SliceElements(0, 4)))
    .UseBuffer(source, new(PipelineStage.Copy, ResourceAccess.CopyRead))
    .UseBuffer(destination, new(PipelineStage.Copy, ResourceAccess.CopyWrite));
parent.ExportBuffer(destination, new(PipelineStage.Host, ResourceAccess.HostRead));
// parent.Compile → plan.Record → 明示Submit/Waitは変更前のぼかし例と同じ。
~~~

変更後はGraph入口が同じ操作を次の共通宣言へ変換する。

~~~csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Planning;

// sourceは同じframeの初期化済みPlanBuffer<int>で、4要素以上を持つ。
PlanBuffer<int> storage = frame.Plan.CreateBuffer<int>(new()
{
    Count = 4, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback
});
PlanPass copy = frame.Plan.AddPass("copy");
copy.Read(source, new PlanRange(0, 4),
    new(PipelineStage.Copy, ResourceAccess.CopyRead));
PlanBuffer<int> output = copy.Write(storage, new PlanRange(0, 4),
    PlanWriteMode.Discard, new(PipelineStage.Copy, ResourceAccess.CopyWrite));
copy.Copy(source, new PlanRange(0, 4), output, new PlanRange(0, 4));
frame.Plan.Export(output, new(PipelineStage.Host, ResourceAccess.HostRead));
// 宣言完了後のframe.CompileAsync→共通plan.PrepareAsync→plan.ExecuteAsyncの順に呼ぶ。Executeはdeferred CPU・値依存のepoch準備・実送信/完了待機を行う。
~~~

- **内部結果**: 一つのcopy command、sourceのread use、新versionのwrite use、export rootが共通計画に見える。旧contextやcompiled Graphを保持して後からRunする宣言ではない。
- **利用上の違い**: 利用者がGraph viewを使っても、この低水準宣言を直接書いても、version/barrier/所有権の検査を共通化できる。

### 宣言から実行までの契約

~~~text
AsRenderGraph → Import（状態・version・使用権）
 → pass宣言 / typed Invoke → AppendEffect（解析→一回Lower）
 → Export → 共通Compile → epoch Prepare → Record → 明示Submit
 → 実GPU完了 → command-first退役
~~~

- **所有と依存方向**: RenderGraph assemblyがviewとadapterを所有する。Lumyte.Pipelinesの型付きDAGとLumyte.Graphics.PlanningのGraphicsPipelineBuilder、GraphicsPlanBuilder、PlanImage、PlanValue、共通CompiledPipelinePlanとDeclare extensionを利用し、逆依存を作らない。独立executor・allocator・table・二重compileは持たない。Invokeはfactoryとtyped edgeを同scopeへ展開し、別runや不透明Runnerを実行しない。
- **typed能力**: Graphics backendの共通planは公開Declare extensionで同frameへ展開できる。Core基底にGraphics interfaceを実装させない。簡易InvokeはIGraphicsStageContextだけを供給し、それ以上の能力を要求するtemplateを受けない。複合contextは型付きfactoryを明示したDeclareで接続する。
- **admission**: Import、ImageValue、Image、Invoke、AppendEffect、Exportはdevice世代・frame・scope期限・version・producerを検査する。Deviceを含む全opaque子もCPU processor開始前に検証し、公開前と各宣言操作前に再検証する。default/foreign/stale値、失効view、freeze後の追加を拒否し、部分宣言失敗でframeを無効にする。Deviceやbundleをgeneric CPU Readで読む迂回も拒否する。
- **領域と色**: PlanImageは論理bounds、格納ROI、原点と写像、format/view、color/alphaと内容versionを保持する。UnknownをEmptyにせず有限target全域へ保守化し、halo、maskのalpha/輝度、sample/resolveを保つ。同contextの共有nodeの要求ROIをunionし、別context/ROIはinstanceと予算を先に固定する。Analyzeは副作用・確保なしで収束まで反復でき、確定instanceを一回だけLowerする。Graph専用Lowerを作らず共通ImageEffects実装を使い、source/backdrop順・arity・色を全adapterで同じく検査する。
- **versionとtarget**: Importは使用leaseに束縛したincoming stage/access/layout、initializedとcontentVersionを必須としviewから推測しない。CopyToはformat/extentを検査し同targetへのpreserve依存付き後継versionを返す。旧handleは更新せず、外部readerのある旧versionを順序付けまたはpreservation copyで保持する。別名もphysical allocation identityで競合検査する。
- **Exportと保持**: Exportは当frameのrootであり独立使用権ではない。次frameへ残す画像はCompile前のframe.ReserveImageExportと成功後AcquireUseで保持し、consumerも既知状態/version付きでimportする。入力lease、binding、templateと全ownerを全開始taskのdrain・GPU完了・必要command退役まで保持する。
- **one-shotと回収**: ExecuteAsyncは最初のawait前にatomic claimし、既にCompile・公開Prepare済みのrunでdeferred CPU・epoch native準備・Record/Submit/実完了/必要command退役を行う。二度目・同時呼出し・手動Compile競合と失敗/取消し後の再実行を拒否し、次回は新frameを取得する。待機取消しはGPU取消しでなく、Submit受理不明ではownerと予算を隔離する。session.DrainAsyncまたは信頼されたdevice世代退役証明で回収し、証明なしの有限時間解放を保証しない。同期Disposeは暗黙待機せず、cleanup再試行で成功済返却を繰り返さない。

### 契約と API 差分

基準コミットのRenderGraph.cs、CompiledRenderGraph.cs、RenderGraphContext.csとの差分であり、追加は提案APIである。共通型は再定義せずGraph assemblyが所有する境界だけを示す。

~~~diff
 namespace Lumyte.Graphics.RenderGraph
 {
+    public static class RenderGraphFrameExtensions
+    {
+        // 新rootを作らずframe.Planを参照するviewを返す。
+        public static RenderGraph AsRenderGraph<TContext, A>(
+            this GraphicsPipelineBuilder<TContext, A> builder) where TContext : class;
+    }
     public sealed class RenderGraph
     {
-        public RenderGraph(IGraphicDevice? device = null, string name = "render-graph",
-            IRenderGraphObserver? observer = null, RenderGraphExtensions? extensions = null);
+        // frame.AsRenderGraph()で取得し、同scopeを受ける内部constructorで生成する。
-        public RenderGraphPass AddPass(string name, Action<RenderGraphContext> record);
-        public CompiledRenderGraph Compile(long frameId = 0, RenderGraphCaptureOptions? capture = null);
+        // 同frame scopeの宣言view。生command callbackの拡張口は置換する。
+        // 既知のincoming access/layout/initialized/versionを必須とする。未知状態は拒否。
+        public PlanImage ImportImage(IGraphicsTextureView view, IDisposable useLease,
+            ImageDescription description, InteropState incoming, ulong contentVersion);
+        // producer依存、incoming access/layout/initialized/versionと使用権を継承。
+        public PlanImage ImportImage(InteropImageVersion input);
+        // copy可能format/extentを検証。同targetへのpreserve依存付き新version。
+        public PlanImage CopyTo(PlanImage source, InteropImageVersion target);
+        public PlanImage AppendEffect(UnaryImageEffectDefinition effect, PlanImage input);
+        public PlanImage AppendEffect(BinaryImageEffectDefinition effect, PlanImage source, PlanImage backdrop);
+        public PlanValue<O> Invoke<A, O>(IPipelineTemplate<IGraphicsStageContext, A, O> source, PlanValue<A> input);
+        public PlanValue<Device<ImageSchema>> ImageValue(PlanImage image);
+        public PlanImage Image(PlanValue<Device<ImageSchema>> value);
+        public void Export(PlanImage image);
     }
-    public sealed class CompiledRenderGraph : IDisposable
-    {
-        // Record中に一時資源と登録表を準備する。
-        public void Record(IGraphicsCommandBuffer commands);
-    }
-    public sealed class RenderGraphContext;
 }
~~~

- **template**: IPipelineTemplate<TContext, A, O>は同じcontextのDeclare extensionへ渡す。Core基底にGraphics interfaceを追加しない。RenderGraphの簡易Invokeは同frameのIGraphicsStageContextだけを供給し、それ以上の能力を要求するtemplateを受け取らない。複合contextでは型付きfactoryを渡すDeclareを使う。factory/processorは公開契約であり、外部作者も同じ宣言・検証を通す。DeviceをCPU可読にせず、Deviceを含むbundleも再帰的に制限し、Graphics能力のviewから宣言を追加する。

## 検討した代替案

- GraphをPipelineの不透明な一nodeとして実行する: 移行は小さいが内部資源・依存・tableと完了が共通compileから見えない。
- Graph作者にもIPipelineDefinitionを必須にする: 構文は揃うが直接resource/passを宣言する役割を失う。同じIRへの直接変換を選ぶ。
- Graph用とPipeline用に効果実装を二つ置く: 領域・色・arityと資源使用が重複するため共通Analyze/Lowerを利用する。

## 結果と影響

Graph直書きと型付き部品を同じframeで構成できる。旧constructor、callback AddPass、Compile/RecordとRenderGraphContext依存の利用側を変更し、互換executorを残さない。

- **変換の受入条件**: copyのrange・stage/access/layout・read/write versionとexport rootが共通IRへ見え、独立compile・allocation・table・submitがないことを確認する。
- **共有の受入条件**: Graphとtyped Invokeで同じLower/kernelを使い、ROI union、別context、色、二入力arityと順序を検証する。dead producerはallocation/table/uploadを作らない。
- **境界の受入条件**: 全opaque子のforeign/stale/default、scope閉鎖後の追加、未知incoming state、誤target/version、CPU Readを拒否する。外部readerのある旧version、import/export保持、取消し・受理不明・cleanup再試行、one-shot競合と新frameへの移行を確認する。
- **検証の分離**: 文書・CPU構造・native統合・GPU画素・Browser/AOTを分け、文書だけで実装成立やbackend対応・速度改善を認定しない。

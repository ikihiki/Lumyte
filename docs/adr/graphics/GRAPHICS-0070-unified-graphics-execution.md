# ADR-GRAPHICS-0070: 描画・型付き処理・画像効果を一つのGPU実行計画へ統合する

- 状態: 採用
- 日付: 2026-11-27
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`
- 変更関係: 一部変更
- 変更元: 下記「過去の判断との関係」に対象節と継続範囲を示す。
- 変更対象: GPU処理の展開、資源と引数登録表の所有、準備時期、送信と退役を共通の計画へ集約する。
- 継続する判断: 不変の描画記録、描画順、画素と色の意味、C#転送配置、明示的な送信、GPU完了までの資源保持。

## 背景

2D・3D描画と画像効果を組み合わせる作者が、入口ごとに分散したGPU準備と所有権を一つの計画で扱えるようにする。

- **利用者の負担**: 入出力だけでなく、資源宣言・引数登録・準備・解放を接続する必要があり、部品ごとにGPU資源とtableを所有すると効果実装と寿命管理が重複する。
- **基準コードの効果**: 基準コミットの src/Graphics/Lumyte.Graphics.ImageEffects/ImageEffectDefinition.cs の AppendPassesはRenderGraphを受け取る。EffectGpuPass.csが一時画像とpassを作り、EffectPreparationContext.csが固定資源を保持する。
- **基準コードの分散準備**: src/Graphics/Lumyte.Graphics.Drawing2D/Execution/DrawingArgumentPlan2D.cs が描画引数とupload、src/Graphics/Lumyte.Graphics.RenderGraph/GraphShaderResourceOwner.cs がlive passのtableを準備する。ここでは共通計画に集約する所有境界を扱い、個別frontendの構成APIは定義しない。
- **統合する理由**: 共通ArgumentTablePlanの利用だけでは資源identity・生存期間・完了判定は揃わないため、呼出し口を残しつつ計画と実行機構を共通化する。

## 決定

Graphicsへ射影した型付きPipelineと画像効果を、同じ資源と引数の宣言を持つ共通GPU実行計画で評価・準備・実行する。一般Coreの既定CPU評価をframe実行へ置き換える判断ではない。共通の型・計画・所有・実行を決め、frontend固有の入力形式と方式選択は対象外とする。

- **Stageの依存**: 各StageがGPU・Execution等の必要能力をcontext型で宣言し、Pipeline本体は具象サービスに依存しない。
- **入口**: Pipelineは型付き算法、効果は画像の意味を宣言する。上位frontendも同frameへ宣言できるが、共通実行基盤はその入力形式や方式選択を所有しない。
- **変換**: 効果は領域と色を解析した後、一つのLower実装から共通passを宣言する。
- **実行の責務**: 資源、引数table、barrier、準備、送信、実完了、退役を共通実行基盤へ集約する。
- **移行**: 既存実装と利用側を直接変更し、ソース・バイナリ互換、旧実行器、旧効果実装、互換facade、不透明な旧callback wrapperを残さない。
- **低水準境界**: Graphics抽象とnative backendを共通基盤と明示interop segmentで使う。管理対象componentに独立allocator・table・送信経路を作らせず、直接systemも共同hostの台帳から送信する。

### 利用者の変更前・変更後

画像効果作者は、Graphへのpass追加と資源保持から、解析と共通宣言だけの実装へ移行する。変更前は基準コミットの src/Graphics/Lumyte.Graphics.ImageEffects/ImageEffectDefinition.cs の作者実装境界である。

~~~csharp
// 変更前：基準コードの抽象メンバー。
public abstract EffectImage AppendPasses(EffectPreparationContext context,
    Lumyte.Graphics.RenderGraph.RenderGraph plan, ReadOnlySpan<EffectImage> inputs);
~~~

変更後の効果作者は副作用のないAnalyzeと共通宣言だけのLowerを実装する。呼出し側は次の提案APIで型付きDAGを同じframeへ宣言する。

~~~csharp
using Lumyte.Pipelines;
using Lumyte.Graphics.Planning;
using Lumyte.Graphics.ImageEffects;

var g = new PipelineBuilder<IGraphicsStageContext, Device<ImageSchema>>(pipelineBudget, inputDescription);
var blurred = g.Input.Then(Effects.Stage(new GaussianBlurEffect(3, 3)));
var template = g.Define(blurred);
var contexts = new GraphicsContextFactory(frame);
// inputは同frameへimport済みDevice<ImageSchema>宣言。
var result = template.Declare(frame.Plan, contexts, frame.Plan.Input(input));
frame.Plan.Export(result);
var executable = await frame.CompileAsync(ct);
using var preparedRun = await executable.PrepareAsync(ct);
using var completed = await executable.ExecuteAsync(preparedRun, ct);
completed.Dispose();
preparedRun.Dispose();
await executable.RetireAsync();
frame.Dispose(); // Compile成功後は非所有。回収はplanが担当。
contexts.Dispose(); // 失敗時はdrain・回収まで保持する。
~~~

session、shader、入力の独立使用lease、有限予算、GraphicsExecutionModuleの登録と開始・固定owner pumpは初期化済みとする。Deviceは画素ではなく配置とproducer依存であり、借用allocationの所有権を移さない。同期Disposeは暗黙待機しない。二画像合成はsource、backdrop順の二入力Stageであり単項Thenへ接続できない。

### 責務と全体図

入口の意味論・型付き処理・GPU資源計画を分け、実行と所有権だけを共通化する。

### 入口から実行までの見取り図

各入口の記述を個々の資源・pass・引数へ展開し、同じframeの共通計画に合流させる。

~~~text
RenderGraphのresource/pass宣言 ─────────────────────┐
Effect定義 → 要求領域・色の解析 → 一回のLower ──────┤
Canvas/scene → 型付き入力buffer束 → Drawing Pipeline ─┼→ 共通の資源version/use/pass/argument宣言
PipelineのStage/Then → template展開 → processor ───┘
    → Compile: culling・依存順・配置とbinding計画
    → Prepare: native資源・table・payload・PSO/binding
    → Record → 明示Submit → 実GPU完了 → commandとownerの退役
~~~

- **共通IR**: native commandではなく、producer、内容version、view/range、stage/access/layout、typed argument recipeを持つ宣言である。
- **CPUとGPUの違い**: CPU stageは入力ready後にCPU値を計算する。Graphics stageのplanning factoryはGPU仕事の有限recipeを宣言し、この時点ではCPU結果の取得もGPU上のdraw/dispatchも行わない。
- **実行主体**: 各Stageが型付きcontextから必要なサービスを要求し、CPU処理やExecutionへの配送を選ぶ。Pipeline本体はGPU・Executionの具象型へ依存しない。Graphics実行hostは別接続の固定ownerから明示送信と完了待機を担う。
- **例の読み方**: 変更後の例は採用する全体契約を説明する。初期化済みのframe、kernel、schema、入力の使用leaseを省略し、上位のAsRenderGraphやEffects.Stageと、低水準の宣言APIを区別する。基準ソースの実在APIは「変更前」と明記する。

### 共通計画と所有者

意味論scene、型付き値依存、GPU資源依存を区別したまま、同じ実行基盤で照合する。

- **入口の責務**: sceneは何を描くか、Pipelineはどの算法を接続するか、RenderGraphはGPU資源とpassをどう使うかを宣言する。一意味論nodeと一GPU passの一対一対応は要求しない。
- **sessionの所有**: GraphicsDeviceSessionがdevice世代、artifact/pipeline/sampler cache、資源identity、予算、退役台帳を所有する。global singletonにはしない。
- **frameの所有**: GraphicsPipelineBuilderが一frameの宣言、内容version、使用lease、実行区間、登録要求を保持する。subscopeは制限viewであり、独立allocator・登録表plan・送信権を持たない。
- **依存方向**: 一般的な型付きDAG・lease・評価と回収はCoreへ置く。Coreは画像・device型とExecutionRuntimeへ依存せず、Executionを使うStageだけがその型付きサービスへ依存する。
- **接続**: Graphics部品は共通builderへ初期CPU計算、GPU処理、明示Upload/Downloadを宣言する。独立runのleaseを再帰的なPrepareで継ぎ足さない。
- **部品の拡張**: 公開IStageは不変factoryを持つ。factoryの要求申告を検証してからprocessorを作る。CPU processorは入力leaseを読み不変出力を公開し、Graphics planning factoryは事前にkernel・resource use・argumentsのrecipeを追加する。GPU完了依存なしのeager宣言ではGraphics processorも宣言scopeを使える。外部作者にも同じ契約を適用し、既知型switchで組込み専用経路を作らない。
- **構築と再利用**: Stageと単項Thenは同じnode追加で、呼出しごとに別nodeを作る。再利用するfactory/artifact一式を定義時に固定する。同じPortはproducerを共有し、多入力Stageで分岐・合流する。foreign graph、cycle、freeze後の変更を拒否する。Buildは算法・schema・artifactを固定し、frameのInvokeは同一scopeへ有限個のinstanceを作る。

### 過去の判断との関係

主要判断はGPU実行基盤の統合である。次の一部を変更し、既存ADRの判断本文は保持する。

- **[GRAPHICS-0015](GRAPHICS-0015-render-graph.md#決定)の「責務と実装範囲」「実用版の所有権とculling」**
  - **変更**: RenderGraph独自のcompile・一時資源・記録ownerを共通実行計画へ移す。
  - **維持**: 宣言に基づく依存・barrier・生存判定、明示送信。

### 参照根拠の区分

本ADRの根拠は冒頭の固定基準コミットに存在する過去ADRとソースに限定し、追加提案の契約と実在APIを区別する。

- **過去の判断**: 前節の過去ADRと対象節を使い、変更範囲と継続範囲を分ける。
- **Graphics抽象**: src/Graphics/Lumyte.Graphics.Abstractions/IGraphicsCommandBuffer.cs、IRenderEncoder.cs、IGraphicsQueue.cs、QueueSubmitDesc.cs、IGraphicsSubmission.cs、IGraphicsSwapchain.cs、IGraphicsSurfaceFrame.cs、IGraphicsSemaphore.cs の記録・明示同期・所有契約を使う。
- **実行と表示**: src/Core/Lumyte.Execution/ExecutionRuntime.cs のpump、src/UI/Lumyte.UI.Application/UiHostPresenter.cs の取得・準備・表示順序を使う。Planningの新APIは本ADRの追加設計であり、基準実装の機能とは扱わない。

### 混合CPU・GPUと画像frontendの接続

次は混合実行の依存を示す設計例であり、transfer/cpuは作者から渡すIStage群を表す。

~~~csharp
using Lumyte.Pipelines;
using Lumyte.Graphics.Planning;
using Lumyte.Graphics.ImageEffects;

// cpu.Normalize / AdjustはIPipelineContext（またはIExecutionStageContext）を要求。
// transferはIGraphicsStageContextを要求。graphは両者を明示的に合成する。
// cpu.Normalize / Adjust: Host<ImageSchema> → Host<ImageSchema>
// transfer.Upload: Host<ImageSchema> → Device<ImageSchema>
// transfer.Download: Device<ImageSchema> → Host<ImageSchema>
var g = new PipelineBuilder<IGraphicsExecutionContext, Host<ImageSchema>>(pipelineBudget, inputDescription);
var cpuInput = g.Input.Then(cpu.Normalize);
var gpuInput = cpuInput.Then(transfer.Upload);
var gpuResult = gpuInput.Then(Effects.Stage(new GaussianBlurEffect(3, 3)));
var cpuResult = gpuResult.Then(transfer.Download);
var adjusted = cpuResult.Then(cpu.Adjust);
var nextGpuInput = adjusted.Then(transfer.Upload);
var final = nextGpuInput.Then(Effects.Stage(new TintEffect(scale, kernel, sampler)));
var definition = g.Define(final);
// contextsは作者供給のIPipelineContextFactory<IGraphicsExecutionContext>。
// sourceFrameに束縛し、GraphicsとExecutionの両能力を明示供給する。
// inputは取得済みの有限extentを持つHost<ImageSchema>。
var template = definition;
PlanValue<Host<ImageSchema>> root = sourceFrame.Plan.Input(input);
PlanValue<Device<ImageSchema>> finalValue = template.Declare(sourceFrame.Plan, contexts, root);
// Imageはsymbolic出力の射影。画素/実Host/独立export leaseはまだ存在しない。
PlanImage output = sourceFrame.AsRenderGraph().Image(finalValue);
sourceFrame.AsRenderGraph().Export(output);
var executable = await sourceFrame.CompileAsync(ct);
using var preparedRun = await executable.PrepareAsync(ct);
using var completed = await executable.ExecuteAsync(preparedRun, ct); // 一回claimで全epochとdeferred CPU処理を進める。
// 成功後にcontextsを返す。失敗時は全開始仕事のdrain/回収まで保持する。
// 次frameへ残す場合はCompile前にframe.ReserveImageExport(output)、成功後にAcquireUseする。
completed.Dispose();
preparedRun.Dispose();
await executable.RetireAsync();
sourceFrame.Dispose(); // 移管済資源を解放しない。
~~~

### 2Dから一回のframe実行へ

~~~csharp
// 各描画要求で新しいframeを取得する。sessionとrendererはloop外で構築済み。
var frame = session.CreateBuilder(pipelineBudget, new("core.unit", 1, "unit", 1, 0));
var contexts = new GraphicsContextFactory(frame);
DrawingInputBuffers2D inputs = DrawingInputs2D.FromSnapshot(frame, immutableScene);
PlanImage image = renderer.Declare(frame, inputs, contexts);
frame.AsRenderGraph().Export(image);
var executable = await frame.CompileAsync(ct);
using var preparedRun = await executable.PrepareAsync(ct);
using var completed = await executable.ExecuteAsync(preparedRun, ct);
// await executable.ExecuteAsync(preparedRun, ct); // 二度目は拒否。失敗/取消し後の再呼出しも不可。
// 次回は新しいframeへ宣言する。
completed.Dispose();
preparedRun.Dispose();
await executable.RetireAsync();
frame.Dispose(); // Compile成功後は非所有。回収はplanが担当。
contexts.Dispose(); // 失敗時はdrain/回収まで保持する。
~~~

### 高度な画像exportと別frame表示

~~~csharp
using Lumyte.Graphics.Planning;
using Lumyte.Graphics.RenderGraph;

// sourceFrameには同frameの全仕事を宣言し、outputを最終画像として射影済みとする。
// source側共通plan.ExecuteAsyncを先行実行せず、この予約付き手動経路を選ぶ。
// すべてのlocal ownerは取得直後にアプリの回収台帳へ登録し、失敗時も保持する。
sourceFrame.AsRenderGraph().Export(output);
GraphicsImageExportReservation reserved = sourceFrame.ReserveImageExport(output);
var compiled = await sourceFrame.CompileAsync(ct);
using var prepared = await compiled.PrepareAsync(ct); // 一回だけ。
using var executed = await compiled.ExecuteAsync(prepared, ct); // 各epochのSubmit/Waitとcommand退役。最終内容を確定。
GraphicsImageExportUseLease use = reserved.AcquireUse();
GraphicsExportedImage value = use.Value; // prepared取得時には読めない。
var displayBatch = session.CreateSubmissionBatch(maximumSegments: 1);
InteropImageLease inputLease = displayBatch.AcquireImage(use);
// 成功したのでuseの返却責任はdisplayBatchへ移った。
var displayFrame = session.CreateBuilder(pipelineBudget, new("core.unit", 1, "unit", 1, 0));
PlanImage input = displayFrame.AsRenderGraph().ImportImage(inputLease.InitialVersion);
// このinputを単一区間の表示frameで取得targetへ合成し、GraphicsSubmissionBatchのSeal・Record・Submit・Present手順で表示する。
// displayBatchのGPU完了・surface release・Retire後にsource側を回収する。
await reserved.RetireAsync(); // 独立useが残っていれば元allocationをまだ返さない。
// 全consumer use返却後だけ：
executed.Dispose();
prepared.Dispose();
await compiled.RetireAsync();
sourceFrame.Dispose(); // 移管済資源を解放しない。
~~~

- **例の範囲**: 最後の三つの退役は表示batchの回収後に行う順序を示す。コメント位置で表示を省略したままsourceを解放する指定ではない。待機・cleanup失敗時は全ownerを台帳に残し、成功済返却を繰り返さず再試行する。新しい表示frameへimportするので、消費済sourceFrameを再実行しない。

### raw・Graph・2Dを同targetへ結合する

次は取得済みの同じtargetをraw scene→Graph postprocess→2D UI→raw overlayの順に使う変更後の例である。directSourcesは公開DirectSegmentSource契約でmanifestと実記録能力を渡すアプリの二systemである。Scene(target)とOverlay(uiOutput)は必要なtarget viewを解決し、native資源とcommand-local準備を完了してからsourceを返す。これらは宣言・準備だけを行い、送信・GPU待機をしない。以下のraw明示例ではpostEffectとrendererへ、未評価CPU Stageを持たず、入力とpayloadの値が確定済みの直接GPU recipeを供給する。通常のCPU decoder/Scan/SelectをdeferするDrawing構成までSealで評価できるという例ではない。その構成では同じmanifest登録後にbatch.CompileAsync→共通Prepare→Executeを使い、CPU評価・全record・実Submit/完了をExecuteへ任せる。

~~~csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Planning;
using Lumyte.Graphics.RenderGraph;
using Lumyte.Graphics.Drawing2D;

// hostが保持するacquiredを借用する。失敗時もbatchはsessionに残る。
async Task PrepareMixedAsync(GraphicsSubmissionBatch batch, IGraphicsSurfaceFrame acquired,
    DrawingSceneSnapshot2D uiSnapshot, Action onSurfaceRegistered, CancellationToken ct)
{
    InteropImageLease target = null!;
    DirectSegmentSource sceneSource = null!;
    await graphicsOwner.InvokeAsync(() =>
    {
        target = batch.AcquireSurfaceImage(acquired);
        onSurfaceRegistered(); // アプリのno-throw代入。成功登録直後、次の失敗点より前。
        sceneSource = directSources.Scene(target); // 実command-local準備も固定owner上。
    });
    DirectSegmentHandle scene = batch.AddDirect(sceneSource);
    InteropImageVersion sceneOutput = batch.Output(scene, target);

    var frame = session.CreateBuilder(pipelineBudget, new("core.unit", 1, "unit", 1, 0));
    var graph = frame.AsRenderGraph();
    PlanImage sceneImage = graph.ImportImage(sceneOutput);
    PlanImage post = graph.AppendEffect(postEffect, sceneImage);
    PlanImage composed = graph.CopyTo(post, sceneOutput); // 同targetの新versionを作る。
    var contexts = new GraphicsContextFactory(frame);
    batch.Own(contexts); // 同じ回収台帳への一回の移管。
    DrawingInputBuffers2D uiInputs = DrawingInputs2D.FromSnapshot(frame, uiSnapshot);
    PlanImage withUi = renderer.DeclareOnto(frame, uiInputs, contexts, composed);
    InteropImageVersion uiOutput = batch.AddBuilder(frame, withUi);
    DirectSegmentSource overlaySource = null!;
    await graphicsOwner.InvokeAsync(() => overlaySource = directSources.Overlay(uiOutput));
    DirectSegmentHandle overlay = batch.AddDirect(overlaySource);
    batch.ExportForPresent(batch.Output(overlay, target));

    await batch.SealAsync(ct); // 全体compile/barrier・全native準備・structured Record/Finish完了。
    PreparedSubmissionSegment a = await batch.RecordDirectAsync(scene, ct);
    // structured builder由来の記録/Finishは上のSealAsync内で完了済み。
    PreparedSubmissionSegment c = await batch.RecordDirectAsync(overlay, ct);
    // ここまではSubmitなし。別finished bufferとticket。共同hostがこのbatchを明示送信する。
}
~~~

- **準備と使用**: AddDirectのsourceは未記録の実commandを含む。Seal後、RecordDirectAsyncは固定owner上でそのcommandを渡して同期recordし、Finishする。command-local準備は記録前に完了し、callback中の追加allocation/table登録を認めない。SealAsyncが全segmentの既知native準備とstructured Record/Finishを完了する。実値確定済・単一queue/epochに限定し、CPU Stage評価やGPU完了待ちが必要な構成はSealの事前検証で実効果前に拒否する。通常のwhole-batch Compile→Prepare→ExecuteではExecute内coordinatorが記録から実Submit/完了まで所有する。
- **入力状態**: AcquireSurfaceImageはbackendから実際の取得image identityと初期state/accessを受け取り、独立した使用leaseを発行する。初回Undefinedか再利用Presentかをアプリが推測しない。hostは元のIGraphicsSurfaceFrameを保持し、使用lease返却だけでsurfaceを解放しない。一般importにもinitialized/content versionとincoming access scopeを必須とし、layoutだけのimportでraw producerのwrite依存を失わない。
- **同targetの書込み**: CopyToとDeclareOntoは前versionを読み必要範囲をpreserveし、新versionを返す。2DのLoad/painter/backdrop規則を維持し、UIだけtargetをclearし直さない。raw overlayもuiOutputをpreserveするmanifestを持つ。
- **private出力の構成**: 各systemが別offscreen出力を作り、export/importして最後に合成する構成も選べる。同じidentity/version/使用leaseを渡し、独立snapshotと偽らない。同batch内のinterop versionは未完了producerの依存を伝える宣言handleであり、GPU完了・退役後にValueを公開する独立export leaseとは区別する。旧version保存のcopy・非alias配置は共通台帳が一度だけ決定する。

### 画像による手動結果の利用

同じ一回のぼかしについて、変更前はGraph固有のcompile結果を記録し、送信と完了待機を接続する。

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
// GPU完了後にcommand、planを返す。
~~~

変更後は、入力の組立て方にかかわらず同じCompiledPipelinePlanを受け取る。次は直接宣言を入力にした提案APIの例であり、template.Declareで作った同frameの出力でもCompile以降は同じである。

session、device、入力viewと独立use lease、既知のincoming state/version、有限予算、GraphicsExecutionModuleの登録・開始は初期化済みとする。固定ownerのphase pumpを非同期待機中も続け、取得した全ownerを直ちにアプリの回収台帳へ登録する。

~~~csharp
using Lumyte.Graphics.Planning;
using Lumyte.Graphics.RenderGraph;
using Lumyte.Graphics.ImageEffects;

var frame = session.CreateBuilder(pipelineBudget, new("core.unit", 1, "unit", 1, 0));
var graph = frame.AsRenderGraph();
PlanImage input = graph.ImportImage(sourceView, sourceUseLease, description, incoming, contentVersion);
PlanImage output = graph.AppendEffect(new GaussianBlurEffect(3, 3), input);
graph.Export(output);
var result = await frame.CompileAsync(ct);
using var prepared = await result.PrepareAsync(ct); // 一回だけ。
using var executed = await result.ExecuteAsync(prepared, ct); // 全epochの実GPU完了と必要command退役。

executed.Dispose(); // 結果scopeのpinを先に返す。
prepared.Dispose();
await result.RetireAsync();
frame.Dispose(); // Compile成功後は非所有。回収はplanが担当。
~~~

正常時の退役順を示す例である。失敗・取消しではownerを保持してdrain・回収へ進み、無条件Disposeで解放しない。手動経路はPresentを暗黙実行せず、表示は別途取得targetと共同送信の契約へ接続する。

### 画像による即時宣言

同じ入力へ一回のぼかしを行う。変更前は固定基準コードで効果を親Graphへ追加し、利用者が記録・送信・待機を接続する。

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
// GPU完了後にcommand、planを返す。
~~~

変更後は、直接宣言から共通結果を明示的に受け取る。session、予算、device、入力view、独立sourceUseLeaseと既知incoming state/version、GraphicsExecutionModuleの登録・開始は用意済みとし、固定owner phaseを待機中もpumpする。

~~~csharp
using Lumyte.Graphics.Planning;
using Lumyte.Graphics.RenderGraph;
using Lumyte.Graphics.ImageEffects;

var frame = session.CreateBuilder(pipelineBudget, new("core.unit", 1, "unit", 1, 0));
var graph = frame.AsRenderGraph();
PlanImage input = graph.ImportImage(sourceView, sourceUseLease, description, incoming, contentVersion);
PlanImage output = graph.AppendEffect(new GaussianBlurEffect(3, 3), input);
graph.Export(output);
var result = await frame.CompileAsync(ct);
using var prepared = await result.PrepareAsync(ct);
using var executed = await result.ExecuteAsync(prepared, ct);

executed.Dispose(); // 結果scopeのpinを先に返す。
prepared.Dispose();
await result.RetireAsync();
frame.Dispose(); // Compile成功後は非所有。回収はplanが担当。
~~~

各ownerは取得直後に回収台帳へ登録する。例の退役は正常時だけを示し、失敗・取消しでは全開始仕事のdrain・GPU完了と必要command退役まで保持する。この例は当frameのoffscreen出力であり、独立画像の公開や暗黙Presentは行わない。

### 画像によるテンプレート宣言

同じ入力画像へ一回のぼかしを行う。変更前は基準コードのGraphに毎回効果を追加し、記録と明示送信を利用側が接続する。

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
// GPU完了後にcommand、planを返す。
~~~

変更後は処理の接続をloop外でBuildし、各frameで新しい入力とcontextを束縛する。session、pipelineBudget、GraphicsExecutionModuleの登録・開始、deviceと独立入力使用権は初期化済みとし、固定ownerのphase pumpを待機中も継続する。

~~~csharp
using Lumyte.Pipelines;
using Lumyte.Graphics.Planning;
using Lumyte.Graphics.RenderGraph;
using Lumyte.Graphics.ImageEffects;

// loop外。不変definitionとtemplateを保持する。
var g = new PipelineBuilder<IGraphicsStageContext, Device<ImageSchema>>(pipelineBudget, inputDescription);
var definition = g.Define(g.Input.Then(Effects.Stage(new GaussianBlurEffect(3, 3))));
IPipelineDefinition<IGraphicsStageContext, Device<ImageSchema>, Device<ImageSchema>> template =
    definition;

// frameごと。sourceUseLeaseはこの回専用の独立使用権。
var frame = session.CreateBuilder(pipelineBudget, new("core.unit", 1, "unit", 1, 0));
var contexts = new GraphicsContextFactory(frame);
var graph = frame.AsRenderGraph();
PlanImage input = graph.ImportImage(sourceView, sourceUseLease, description, incoming, contentVersion);
PlanValue<Device<ImageSchema>> output = template.Declare(frame.Plan, contexts, graph.ImageValue(input));
graph.Export(graph.Image(output));
var result = await frame.CompileAsync(ct);
using var prepared = await result.PrepareAsync(ct);
using var executed = await result.ExecuteAsync(prepared, ct);

executed.Dispose(); // 結果scopeのpinを先に返す。
prepared.Dispose();
await result.RetireAsync();
frame.Dispose(); // Compile成功後は非所有。回収はplanが担当。
contexts.Dispose();
// 次回は新frame・新context binding・独立入力useでDeclare以降を繰り返す。
// template.Dispose()は全frameの利用終了後に行う。
~~~

全ownerを取得直後に回収台帳へ登録する。正常時だけを示した例であり、失敗時はcontexts、templateと入力使用権を全開始仕事のdrain・GPU完了・必要command退役まで保持する。次frameへ画像を残す場合は、Export後、Compileより前にframe.ReserveImageExport(output)で予約し、共通Prepare→Executeの成功後にreservation.AcquireUse()で独立保持する。

### 即時画像宣言とtemplateの混在

直接宣言のproducerを同frameのtyped portへ渡せば、その途中に再利用部品を挿入できる。次例は二段のぼかしであり、先の一回ぼかしと同じ効果の比較例ではない。

~~~csharp
using Lumyte.Pipelines;
using Lumyte.Graphics.Planning;
using Lumyte.Graphics.RenderGraph;
using Lumyte.Graphics.ImageEffects;

// 別の新しいframeで、inputとgraphを既知状態・独立use付きで用意済み。
// templateは同sessionでloop外にBuildした一回ぼかし定義。
PlanImage first = graph.AppendEffect(new GaussianBlurEffect(3, 3), input);
var second = graph.Invoke(template, graph.ImageValue(first));
graph.Export(graph.Image(second));
var result = await frame.CompileAsync(ct);
// 以降は「画像による即時宣言」のplan.Prepare / plan.Execute / 回収と同じ。
~~~

簡易Invokeが供給するcontextはIGraphicsStageContextだけである。より多い能力を要求するtemplateは、適合するtyped context factoryを渡すDeclareで接続し、実行時のサービス探索で不足を補わない。Invokeはtyped nodeとproducerを同じframeへ展開し、別pipelineの結果leaseだけを継ぎ足さない。

### 画像・2Dの再利用と毎frameの展開

- **能力**: 簡易builder.InvokeはIGraphicsStageContextだけを供給する。複合contextは作者が型付きfactoryを明示したDeclareで渡し、暗黙サービス探索で能力を補わない。
- **混在**: 直接宣言で作ったPlanImageをgraph.ImageValueでtyped入力へ射影して同frameのtemplateへ渡せる。Invokeはnodeとproducerを同じgraphへ展開するので、別runの結果leaseを接続する境界ではない。

~~~csharp
// 別の新frame。graph/inputは同frame、templateは「画像によるテンプレート宣言」の保持済み定義。
// 二段のぼかし。一段目は直接宣言、二段目はtemplateを使用する。
PlanImage first = graph.AppendEffect(new GaussianBlurEffect(3, 3), input);
var second = graph.Invoke(template, graph.ImageValue(first));
graph.Export(graph.Image(second));
var result = await frame.CompileAsync(ct);
// 「画像によるテンプレート宣言」と同じ一回のplan.Prepare / plan.Executeへ渡す。
~~~

2Dのdecoder選択や有界展開も、この定義とframe instanceの区別に従う。例えばDrawingPipelineDefinition2Dは入力全体の構造解析・選択・任意typed IRへのdecodeと元順の合流を保持し、毎入力のsnapshot-bound選択を同frameへ展開する。命令ごとの再Build、command種類による強制分割、外側で独立Pipelineを順次実行する方式にはしない。

### 直接宣言をfrontendへ接続する条件

- **構築**: frame.Planを直接使ってもAsRenderGraph viewを使っても、独立Graphや不透明Runを内包しない。全componentが同じIRへ宣言し、Graph専用allocator/table/二重compileを持たない。

- **効果**: AppendEffectは共通AnalyzeでROI・色・alphaを解析し、確定instanceを一回Lowerする。Graph入口だけ別kernel実装にせず、単項・二項のarityとsource/backdrop順を保つ。

直接宣言の利用順を明確化する整理であり、公開共通abstract基底・prepared run・二段階実行を追加し、旧未統合案の公開GPU実行peerを内部化する。GraphicsPipelineBuilder、GraphicsPlanBuilder、Graph view、CompiledPipelinePlanの正規宣言をここで重複させず、例は固定基準実装に対する提案APIとして示す。

### 画像合成とtyped bufferの組合せ

- **二入力とbufferの受入条件**: Compositeを単項Thenへ接続できず、Graphのsource/backdrop必須二入力を照合する。Aが書いたtyped buffer versionをBが読み、read-only/foreign/stale/writer不一致をRecord前に拒否する。

### frontendを共同送信へ接続する場合

変更後は同じcommandをmanifest付きsegmentとして登録し、Graphと2Dの処理も同じbatchへ加える。batch自体はsessionが失敗時も保持する。

- **二種類の記録**: RenderGraph・2D・画像効果・typed Graphicsは共通IRへstructuredに展開する。直接command bufferを使うsystemは実際のIGraphicsCommandBufferへ記録でき、その算法をStageやRenderGraphへ書き換える必要はない。直接記録はIR内の不透明な旧Graph.Run nodeではなく、別のfinished bufferを持つ明示interop segmentである。

~~~text
raw scene ── finished CB A ─┐
                          │ entry/exit・version・closureを共同台帳へ登録
Graph postprocess → 2D UI ─┼─ structured IR → Compile/Prepare → finished CB B
raw debug overlay ─ CB C ─┘
    → A → bridge → B → bridge → C → Present状態へのbridge
    → Queue.Submit(全buffer, acquire wait, render-done signal) 一回
    → receiptを全segmentへ一度だけ接続 → surface.Present(render-done)
    → GPU完了 と surface release → command-first退役
~~~

各frontendの出力versionとproducer依存を保ったまま、同じmanifest・receipt・退役規則へ接続する。frontendごとの独立送信や、画像の未宣言clearで順序と内容を変えない。

## 検討した代替案

- 独立した実行器をadapterで接続する: 既存の実装境界を保てるが、効果実装、資源配置、table確定、完了判定の分散が残るため選ばない。
- typed処理をなくしRenderGraphだけにする: resource依存は表せるが、CPU値を含む型付き部品交換と非描画処理の再利用を失う。入口を分け、実行基盤だけを統合する。

## 結果と影響

効果の実装を一つにし、各入口が同じ資源・引数・完了契約で構成できるようにする。

- **得られる効果**: 重複管理と不整合な所有境界をなくす。table数やpass数を一律に減らす保証ではない。
- **移行の負担**: 実装と利用側を一緒に変更し、custom effect、独自batch、DI登録、shader payload接続も書き換える。互換adapterや二重実行経路を維持しない。
- **依存方向**: Coreの型付き構築からGPU/Executionへの具象依存を除き、各Stageと接続assemblyが必要サービスへ依存する。共通Graphics計画の上にRenderGraph・画像効果・Drawing2Dを置く。RenderGraphとtyped Graphicsの循環を作らず、Resources連携は共通sessionへartifact leaseとpublication snapshotを供給する。
- **検証の分離**: CPU構造・所有権、native統合、GPU画像、Browser/AOTを別に確認する。文書検査だけで実装成立・画素一致・速度改善を認定しない。
- **不足時の扱い**: 数値予算、対応backend、filter集合は構築時に明示する。黙った省略や別方式への切替を認めない。

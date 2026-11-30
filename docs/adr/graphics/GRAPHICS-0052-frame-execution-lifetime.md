# ADR-GRAPHICS-0052: frameの一回実行と複数区間・独立出力の寿命を管理する

- 状態: 採用
- 日付: 2026-11-30
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`
- 変更関係: 一部変更
- 変更元: [GRAPHICS-0015](GRAPHICS-0015-render-graph.md#決定)の実用版の所有権とculling。
- 変更対象: 独自compile・一時資源・記録ownerを共通sessionへ移す。
- 継続する判断: 宣言依存・barrier・生存判定、GPU完了まで保持、明示送信。

## 背景

描画要求の作者は、CPUとGPUを往復する依存と、完了後も残す画像の所有権を一つの実行として管理する必要がある。基準コミットのsrc/Graphics/Lumyte.Graphics.RenderGraph/RenderGraph.csのCompileだけでは、型付きCPU評価を含むframe全体の一回実行と独立出力保持を提供しない。

## 決定

GraphicsDeviceSessionの同じ台帳へ宣言とownerを集め、frameの実行権を最初のawait前に一回だけ消費する。全体構造を先に固定し、実GPU完了を挟む区間ごとに準備・実行し、独立画像は実行前の予約と成功後の使用leaseで保持する。

### 利用者の変更前・変更後

変更前は基準コミットのRenderGraph.Compileと明示queue送信をアプリが接続し、CPU依存はアプリの制御フローで管理する。変更後は同じCPU正規化・GPU効果・CPU調整を一つの宣言として登録し、全区間を一回のframe実行で進める。

~~~csharp
using Lumyte.Graphics.RenderGraph;

// 変更前：基準コードのcompileだけでは後段CPU評価まで登録できない。
// graphの宣言と資源使用条件は構築済み。compile済ownerを回収台帳へ登録する。
var compiled = graph.Compile();
// 個別prepare・native記録・明示Submit・完了後のCPU調整はアプリが接続する。
~~~

### CPUとGPUを混在させた場合の変換

CPUがGPU結果を読む箇所を明示Download境界にし、実GPU完了後にCPU値を公開して次のGPU区間へ進む。

- **CPU値**: `Host<TSchema>`はcanonicalなCPU内容であり、CPU stageがscopeのReadHost等を通して読む。
- **Device値**: `Device<TSchema>`はopaqueなGPU配置・内容version・producer依存である。Graphics能力のReadは宣言を読むだけで、CPU Readによる画素・bytes取得は許さない。
- **転送**: UploadとDownloadは依存DAG上の明示stageである。Deviceを必要に応じて暗黙readbackしたり、GPU効果をCPU処理へ置換したりしない。
- **待機**: 非同期GPU待機中に固定ownerを占有せず、実完了後のmap/copy・必要退役を経てHostを公開する。待機取消しだけでGPU資源を返さない。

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
var g = new PipelineGraph<IGraphicsExecutionContext, Host<ImageSchema>>();
var cpuInput = g.Input.Then(cpu.Normalize);
var gpuInput = cpuInput.Then(transfer.Upload);
var gpuResult = gpuInput.Then(Effects.Stage(new GaussianBlurEffect(3, 3)));
var cpuResult = gpuResult.Then(transfer.Download);
var adjusted = cpuResult.Then(cpu.Adjust);
var nextGpuInput = adjusted.Then(transfer.Upload);
var final = nextGpuInput.Then(Effects.Stage(new TintEffect(scale, kernel, sampler)));
var definition = g.Complete(final);
// contextsは作者供給のIPipelineContextFactory<IGraphicsExecutionContext>。
// sourceFrameに束縛し、GraphicsとExecutionの両能力を明示供給する。
// inputは取得済みの有限extentを持つHost<ImageSchema>。
using var template = session.Build(definition, pipelineBudget);
PlanValue<Host<ImageSchema>> root = sourceFrame.Plan.Input(input);
PlanValue<Device<ImageSchema>> finalValue = template.Declare(sourceFrame.Plan, contexts, root);
// Imageはsymbolic出力の射影。画素/実Host/独立export leaseはまだ存在しない。
PlanImage output = sourceFrame.AsRenderGraph().Image(finalValue);
sourceFrame.AsRenderGraph().Export(output);
await sourceFrame.ExecuteAsync(ct); // 一回claimで全epochとdeferred CPU処理を進める。
// 成功後にcontextsを返す。失敗時は全開始仕事のdrain/回収まで保持する。
// 次frameへ残す場合はExecute前にReserveImageExport(output)、成功後にAcquireUseする。
~~~

実行hostはこの宣言を、次の依存順を持つ区間に変換する。

~~~text
初期CPU Normalize
  → Upload → GPU区間0（Blur）→ Submit → 実完了
  → Downloadのmap/copy・producerの必要退役 → Host公開
  → CPU Adjust
  → 次のUploadの値確定 → GPU区間1のPrepare（Tint）
  → Record → Submit → 実完了 → 最終退役
~~~

- **compileする対象**: Declareが後段CPU評価、GPU operator、資源slot・pass・kernel・転送taskの有限manifestを先に登録する。CPU専用factoryは既存processorをdeferred nodeへ包むのを既定とし、初期Normalizeも実行時まで遅延できる。GPU-native factoryは公開IGraphicsStagePlanningFactoryでsymbolic入力からrecipeを宣言する必要があり、Describeの件数上限だけで任意のimperative PrepareAsyncを計画可能とはしない。非対応Graphics stageはsession.Buildで拒否し、不透明Runやfallbackにしない。
- **作者の境界**: planning factoryは不変captureとschema/ExtentExprから構造を確定し、実Host結果を読めない。GPU完了後のCPU結果は予約済みpayload/transfer slotと事前ExtentExprの値だけを埋める。未知pass/kernel/edgeの追加はfreeze後に許さず、通常processorが後からGPU宣言をemitする経路を混合templateで使わない。context能力と自由な作者Stageは維持し、GPU recipeの計画可能性を別の明示契約として要求する。
- **登録時の有限性**: inputのschema/extent、Describeの最大値、展開個数・bytesの積和をcheckedで検証し、DAG node・input snapshot・recipe保持の確保前に共通予算を予約する。実値のactual <= compiledを評価時にも検証し、超過で次区間を準備しない。
- **区間ごとの値**: GPUで得た個数などは事前ExtentExprと最大値の範囲で次のallocation/dispatchに使う。CPU結果が揃う前に後段payloadを確定しない。
- **失敗の範囲**: 区間1の失敗は区間0の外部書込みを取り消さない。全体atomic性が必要ならprivate targetと最終commitを明示する。
- **単一区間との区別**: 最初のCPU計算→Upload→GPU完了だけなら一GPU区間である。Download→CPU→Uploadを含む契約を、一回のnative Prepareや一つのopaque callbackで代用しない。

### compile・prepare・実行区間

全体の構造を先にcompileし、CPUがGPU結果を必要とする境界ごとに実行区間（epoch）を分けてprepareする。

- **宣言と解析**
  1. 確保前に予約し、意味論DAGとtemplate invocationを不変captureする。
  2. 初期CPU producerを実行し、要求ROIを解析・合流してinstanceを確定する。
  3. 各instanceを一回Lowerし、出力・外部write・present・KeepAlive・明示CacheCommitをrootとしてcullする。
- **依存と配置**
  1. 型付き依存、RAW/WAR/WAW、painter順を整列し、readbackで区間を切る。
  2. 仮のallocation生存期間とtable groupへPhysicalBindingUseを加え、保持とbindingを再検証する。
  3. 不成立なら合法なgroup分割か非alias配置へ有限回で保守化する。
- **区間の準備**
  1. 現区間のallocation/view/rangeをmaterializeする。
  2. native table登録→実GpuRef/projection→argument payload patchの順に確定する。
  3. Lower時に最大容量を予約したupload/copy taskを埋め、barrier・load/store・記録台帳とnative準備を確定する。
  4. 全準備成功後だけrecord-readyとし、明示実行hostが記録・送信する。
- **記録の制約**: materialize後に未知の資源・edge・taskを追加しない。Recordは登録・allocation・I/Oをせず、開いたencoderは例外時も閉じる。
- **readback境界**: GPU→Download→CPU→Upload→GPUでは実完了、map/copy、producerの必要退役を確認してHost値を公開する。CPU処理後に次区間をprepareする。
- **動的な個数**: GPU結果の個数は事前宣言したExtentExprと最大値内でallocation/dispatchへ適用する。新効果・未知資源を生む構造変更は拒否する。
- **失敗とatomic性**: 後続prepare失敗で先行GPU書込みをrollbackしない。全体atomicな外部出力が必要ならprivate targetと最終commit passを明示し、追加予算を予約する。単一区間のprepare保証を全区間へ広げない。

### frameごとの一回限りの実行

毎回取得したframeに宣言を集め、offscreenの単独実行はframe.ExecuteAsync一回でCompile・Prepare・実行と正常時の退役を完了する。表示との共同送信はGraphicsSubmissionBatchへrecord-only ticketを渡す単一区間経路を使う。

- **統合する処理**: 全体compile→必要な区間のprepare→Record/Finish/Submit→実GPU完了確認→内部command/prepared/compiledとframeの退役を順に進める。資源と登録の準備をRecordへ戻さない。
- **高々一回**: 有効なframeへの最初の呼出しで、最初のawaitより前に実行権を原子的に消費する。成功後・失敗後・取消し後も同じframeを再実行しない。同時呼出しの敗者と二度目はInvalidOperationExceptionで拒否し、同じ仕事の別Taskを作らない。既に取消されたtokenでの呼出しもframeを消費する。
- **宣言の終了**: 実行開始時に登録済み意味論DAGをsealする。Declareの登録が未完了・失敗なら実行を拒否するが、登録済みdeferred CPU評価が未実行であることは拒否理由にしない。初期CPU値に依存する有界展開・解析・Lowerをcompile中に完了してGPU構造をfreezeし、以後のpass/resource/argument構造追加を拒否する。後段CPU評価は既知slotの値だけを埋める。
- **毎回の取得**: 次の描画にはsession.CreateFrameで新しいscopeを得る。完了したframeをResetして再使用する方式にはしない。sessionと不変templateは再利用する。
- **低水準との排他**: CompileAsync等を使う明示的な低水準経路は保持できるが、同じframeの実行権を共有する。手動Compile後に統合ExecuteAsyncを呼んだり、統合実行中に手動Compileへ入り直したりできない。compiled/preparedの再利用で再送信する迂回も認めない。
- **正常完了**: Taskの成功は単なる送信受理ではなく、実GPU完了と統合経路の内部owner/frame退役までを含む。使用中のleaseが残る場合は保持規則を優先し、安全に退役できる前に次frameの枠を解放しない。
- **失敗と取消し**: 再実行ではなくDrain・Retire・信頼されたdevice世代退役の回収へ進む。受理不明・送信済未完了・進行中mapのownerをsessionに残す。cleanup失敗で主例外を隠さず、同台帳から回収を再試行する。回収の再試行はframeの実行回数に含めず、compile/submitをやり直さない。
- **戻り値と出力**: 統合メソッドはValueTaskで完了を返す。Plan.Exportの宣言だけを独立した使用leaseの取得と扱わない。独立画像が必要なら実行前のReserveImageExportで保持を予約し、成功後のAcquireUseを使う。手動送信接続には高度な低水準経路を選び、同frameで両実行経路を混在させない。

~~~csharp
// 各描画要求で新しいframeを取得する。sessionとrendererはloop外で構築済み。
var frame = session.CreateFrame();
var contexts = new GraphicsContextFactory(frame);
DrawingInputBuffers2D inputs = DrawingInputs2D.FromSnapshot(frame, immutableScene);
PlanImage image = renderer.Declare(frame, inputs, contexts);
frame.AsRenderGraph().Export(image);
await frame.ExecuteAsync(ct);
contexts.Dispose(); // 失敗時はdrain/回収まで保持する。
// await frame.ExecuteAsync(ct); // 二度目は拒否。失敗/取消し後の再呼出しも不可。
// 次回は新しいframeへ宣言する。
~~~

利用者は、次frameに残す出力を実行前にframe.ReserveImageExportで予約し、明示実行の成功後に独立useを取得する。予約が出力rootをliveにし、最終epochの出力も未materializeのまま最大保持bytesを予約する。

~~~csharp
GraphicsImageExportReservation reservation = sourceFrame.ReserveImageExport(output);
await sourceFrame.ExecuteAsync(ct); // 全epochと内部command/frame退役。一回claim。
GraphicsImageExportUseLease use = reservation.AcquireUse();
var displayBatch = session.CreateSubmissionBatch(maximumSegments: 1);
InteropImageLease image = displayBatch.AcquireImage(use); // 成功時だけuse権を移管。
await reservation.RetireAsync(); // useの独立pinは維持。最後のuse返却でallocation回収。
~~~

予約ownerはframe退役後も独立してallocation/view/registrationとretained予算を保持する。利用者は予約をRetireAsync（または安全に退役可能な固定owner上でDispose）し、未移管useも返す。batch移管済useはbatchが返す。予約破棄をGPU完了証明にせず、未完了・失敗・取消し・受理不明ではValue/AcquireUseを拒否する。sessionは未回収ownerと予算をdrainまたはtrusted proofによる回収まで保持し、強制freeしない。予約返却失敗も同台帳で成功済cleanupをskipして再試行する。所属は同frame・世代・producerで照合し、失効scopeと二重公開を拒否する。全開始taskをdrainし、失敗ownerと予算を再試行可能な台帳へ保持する。

高度な手動経路を選ぶ利用者は、compile済み出力を次の順で予約する。通常経路と同じ予約owner・成功公開条件を使い、frameの一回claimも共有する。

- **予約の時点**: source frameで出力をExport rootにして全体Compileした後、Prepare前にCompiledGraphicsPlan.ReserveImageExportを呼ぶ。予約は論理出力・最終producer/epoch・最大extentと保持予算を固定する。後段epochのallocationがまだない時点でも予約でき、未知の出力やdead/foreign outputは拒否する。
- **準備の時点**: CompiledGraphicsPlan.PrepareAsyncは一回だけ呼び、実行全体を代表するPreparedGraphicsExecutionと最初の実行区間の準備を返す。戻り値からAcquireImageExportで予約済の独立export ownerを取得する。最終epochの資源がまだmaterializeされていなくてもownerと予算予約を取得し、viewやValueは未公開とする。
- **実行の時点**: session.CreateExecutionはpreparedを一回だけclaimする。GraphicsExecution.ExecuteAsyncが一回の実行claimで必要epochを進め、各GPU完了→Download/CPU→Upload→次epochの準備を内部で行う。PrepareAsyncやCreateExecutionをepochごとに再呼出ししない。Prepare/AcquireImageExportはSubmitを行わず、明示Executeだけが必要な各epochを送信する。
- **公開と保持**: GraphicsImageExportLease.Valueは最終内容の全producer成功・GPU完了・必要command退役後だけ読める。View、Description、正規化identity/range、確定したOutgoingStateとContentVersionを一緒に返す。部分成功・取消し・受理不明では公開しない。AcquireUseはこの公開済内容に対する独立した使用leaseを発行し、export元ownerをpinする。元export leaseを返しても独立useの保持は失われない。
- **受渡しと回収**: 表示batchはAcquireImage(use)で独立useとそのValueの既知metadataを一回移管する。受渡し前の失敗ではアプリがuseを保持し、成功後はbatchだけが返す。表示のcommand退役までsource allocation/view/registrationをpinし、最後のexport/use解放後にsourceのprepared・compiled・frameを同じcommand-first台帳で回収する。複数の読者はそれぞれ独立useを取得し、writeとの競合は同じidentity/version台帳で検査する。

~~~csharp
using Lumyte.Graphics.Planning;
using Lumyte.Graphics.RenderGraph;

// sourceFrameには同frameの全仕事を宣言し、outputを最終画像として射影済みとする。
// sourceFrame.ExecuteAsyncを先行実行せず、この予約付き手動経路を選ぶ。
// すべてのlocal ownerは取得直後にアプリの回収台帳へ登録し、失敗時も保持する。
sourceFrame.AsRenderGraph().Export(output);
CompiledGraphicsPlan compiled = await sourceFrame.CompileAsync(ct);
GraphicsImageExportReservation reserved = compiled.ReserveImageExport(output);
PreparedGraphicsExecution prepared = await compiled.PrepareAsync(ct); // 一回だけ。
GraphicsImageExportLease exported = prepared.AcquireImageExport(reserved);
GraphicsExecution execution = session.CreateExecution(prepared); // 一回だけclaim。
await execution.ExecuteAsync(ct); // 各epochのSubmit/Waitとcommand退役。最終内容を確定。
GraphicsImageExportUseLease use = exported.AcquireUse();
GraphicsExportedImage value = use.Value; // prepared取得時には読めない。
var displayBatch = session.CreateSubmissionBatch(maximumSegments: 1);
InteropImageLease inputLease = displayBatch.AcquireImage(use);
// 成功したのでuseの返却責任はdisplayBatchへ移った。
var displayFrame = session.CreateFrame();
PlanImage input = displayFrame.AsRenderGraph().ImportImage(inputLease.InitialVersion);
// このinputを単一区間の表示frameで取得targetへ合成し、GraphicsSubmissionBatchのSeal・Record・Submit・Present手順で表示する。
// displayBatchのGPU完了・surface release・Retire後にsource側を回収する。
await exported.RetireAsync(); // 独立useが残っていれば元allocationをまだ返さない。
// 全consumer use返却後だけ：
await compiled.RetireAsync();
await sourceFrame.RetireAsync();
~~~

- **例の範囲**: 最後の三つの退役は表示batchの回収後に行う順序を示す。コメント位置で表示を省略したままsourceを解放する指定ではない。待機・cleanup失敗時は全ownerを台帳に残し、成功済返却を繰り返さず再試行する。新しい表示frameへimportするので、消費済sourceFrameを再実行しない。

### 完了・cache公開・退役

実GPU完了とcommand退役を証明した後にだけ、最終内容をcacheへ公開しownerを返す。

- **状態とticket**: 準備・記録・送信受理・GPU完了・command退役を分ける。ticketをplan、device世代、正確なcommand identity、producer集合へ結び付ける。stage・effect・RenderGraph入口は独自送信せず、待機取消しをGPU取消しと扱わない。
- **受理不明と回収**: Submit受理不明なら依存owner・table・payload・予約を隔離する。既知submissionのDrainと信頼されたdevice世代退役証明による回収を区別する。証明なしの安全な有限時間回収は保証せず、cleanup失敗を同owner台帳へ残し成功済み返却を繰り返さず再試行する。
- **cache候補**: 最終ResourceVersion/view、必要producer集合、実行区間、allocation/payload/registration lease、意味論・artifact keyを保持する。候補化だけでliveにせず、cache生成目的はCacheCommitを明示rootにする。途中producerだけliveの場合や後段のalias上書き時は公開しない。
- **公開条件**: 全必要producer成功、実GPU完了、command退役、最終内容とregistration保持が揃ってから一transactionでResidentへ公開する。部分record失敗・受理不明・cleanup失敗は公開しない。区間ごとの一部成功公開は独立候補を明示したpolicyだけ許し、既定は全体成功とする。
- **keyと予算**: CPU内容cache、配置依存geometry、sample coverage、paint plan、GPU常駐資産、完成画像を分ける。結果に必要なtransform/DPI/sample/color、palette/foreground、背景と資源publication、artifact/device世代だけをkeyに含める。保持量・実行回数・同時peakを別計上し、全in-flight/cache共通ledgerで追加・確保前に予約する。

### 契約と API 差分

以下は固定基準コミットに対する提案宣言であり、基準実装の機能とは扱わない。既存wire ABIと借用allocationの所有権は維持し、呼出し側も新しい宣言・所有契約へ移行する。

~~~diff
 namespace Lumyte.Graphics.Planning
 {
+    // アプリがExecutionRuntimeへ登録し、Host配置なら同じthreadからphaseをpumpする。
+    public sealed class GraphicsExecutionModule : IExecutionModule
+    {
+        public PhaseKey HostPhase { get; }
+        // 固定ownerへの公開配送。async delegateを受けずaction内await不可。
+        // cleanupは停止中も配送可能。handler内再入pumpは禁止。
+        public ValueTask InvokeAsync(Action action, bool cleanup = false);
+    }
+    public sealed class GraphicsDeviceSession : IDisposable
+    {
+        // graphicsOwnerは既存ExecutionRuntimeへ登録済みの固定owner。runtime自体は借用する。
+        public GraphicsDeviceSession(GraphicsExecutionModule execution, IGraphicDevice device,
+            GraphicsPlanningBudget? budget = null);
+        public GraphicsFrameScope CreateFrame();
+        // 1以上かつ予算内の有限上限。同sessionのidentity/回収ledgerを共有。
+        public GraphicsSubmissionBatch CreateSubmissionBatch(int maximumSegments);
+        // CPU専用factoryはdeferred processor wrapperへ。GPU/転送factoryは
+        // planning契約必須。構造が事前宣言不能ならBuildで明示失敗、Run/fallback禁止。
+        public GraphicsPipelineTemplate<TContext, A, O> Build<TContext, A, O>(
+            IPipelineDefinition<TContext, A, O> definition, PipelineBudget pipelineBudget)
+            where TContext : class;
+        public GraphicsExecution CreateExecution(PreparedGraphicsExecution prepared);
+        // 登録済batch/部分prepareもGPU側をdrain。surface未releaseのpinは残し、
+        // hostの明示release確認後にRetireを再試行する。surfaceを暗黙Presentしない。
+        public ValueTask DrainAsync();
+        public ValueTask RetireAsync();
+        // 使用中/隔離中は拒否。暗黙wait/device破壊はしない。
+        public void Dispose();
+    }
+    public sealed class GraphicsPipelineTemplate<TContext, A, O> :
+        IGraphicsPlanSource<TContext, A, O>, IDisposable where TContext : class
+    {
+        // definitionのcontext要件を保持。別pipelineを実行するopaque nodeではない。
+        // 全node/edge・CPU deferred評価・GPU recipe/transfer slotを予算予約後に登録。
+        // Host未評価でも完了でき、freeze後に未知pass/kernelを追加しない。
+        public PlanValue<O> Declare(GraphicsPlanBuilder builder,
+            IPipelineContextFactory<TContext> contexts, PlanValue<A> input);
+        public void Dispose();
+    }
+    public sealed class GraphicsFrameScope : IDisposable
+    {
+        // 上位のRenderGraph/効果型へ逆依存しない共通builder。
+        public GraphicsPlanBuilder Plan { get; }
+        // Execute前だけ。同frame最終出力をroot化し、最大extent/retained予算を予約。
+        public GraphicsImageExportReservation ReserveImageExport(PlanImage output);
+        // 通常経路。呼出し時に一回だけframeを消費し、compile/prepare/execute/正常退役を統合。
+        // 失敗/取消し後の再実行も拒否。受理不明のownerはsessionの回収台帳に残す。
+        public ValueTask ExecuteAsync(CancellationToken cancellationToken = default);
+        // 同じatomic one-shotを消費。Seal済予約では唯一のrecord継続。
+        // 単一epochだけ。finished buffersとticketを返しSubmit/Present/Waitなし。
+        public ValueTask<PreparedSubmissionSegment> RecordForSubmissionAsync(
+            GraphicsSubmissionBatch batch, CancellationToken cancellationToken = default);
+        // 高度な明示経路。同じ実行権を消費し、統合ExecuteAsyncとの併用を拒否する。
+        public ValueTask<CompiledGraphicsPlan> CompileAsync(CancellationToken cancellationToken);
+        public ValueTask RetireAsync();
+    }
+    public sealed class CompiledGraphicsPlan : IDisposable
+    {
+        // Export済の最終PlanImageだけ。Prepare前に論理producer/epoch/最大保持量を予約。
+        public GraphicsImageExportReservation ReserveImageExport(PlanImage output);
+        // 一回だけ。最初の区間を準備し、全epochの実行/ownerを代表するpreparedを返す。
+        // 後段の区間準備は唯一のGraphicsExecutionが内部で進める。Submitなし。
+        public ValueTask<PreparedGraphicsExecution> PrepareAsync(CancellationToken cancellationToken);
+        // export/useを含むprepared ownerが残れば拒否し、回収台帳で再試行可能。
+        public ValueTask RetireAsync();
+    }
+    // compiledが発行。default/foreign/stale・Prepare後の予約追加を拒否。
+    public sealed class GraphicsImageExportReservation : IDisposable
+    {
+        // 全producer成功・GPU完了・command退役後だけ。通常/高度経路の共通公開条件。
+        public GraphicsExportedImage Value { get; }
+        public GraphicsImageExportUseLease AcquireUse();
+        public ValueTask RetireAsync(); // 独立useは維持、失敗時は台帳に保持して再試行。
+        public void Dispose(); // 固定owner上だけ。未完了/隔離中の強制解放は拒否。
+    }
+    public sealed class PreparedGraphicsExecution : IDisposable
+    {
+        // 初期Prepare後、CreateExecution前に一予約一回だけ独立ownerを取得。
+        // 最終epoch未materializeでも予約とownerをpin。SubmitもValue公開もしない。
+        public GraphicsImageExportLease AcquireImageExport(GraphicsImageExportReservation reservation);
+        public void Dispose(); // 実行中は拒否。退役時もexport/use保持資源を解放しない。
+    }
+    public sealed record GraphicsExportedImage
+    {
+        // 借用view。DescriptionとOutgoingState/versionは同じ最終内容に束縛。
+        public IGraphicsTextureView View { get; }
+        public ImageDescription Description { get; }
+        public GraphicsAllocationIdentity Identity { get; }
+        public InteropSubresources Range { get; }
+        public InteropState OutgoingState { get; }
+        public ulong ContentVersion { get; }
+    }
+    public sealed class GraphicsImageExportLease
+    {
+        // 全最終producer成功・GPU完了・必要command退役後だけ。未完了/失敗時は拒否。
+        public GraphicsExportedImage Value { get; }
+        // 未返却leaseの公開済内容だけ。有限予算を予約して独立pinする。
+        // 元lease返却後もuseが生存し、実allocationは共通ledgerで一回だけ課金。
+        public GraphicsImageExportUseLease AcquireUse();
+        public ValueTask RetireAsync(); // 固定ownerへ配送。成功済返却は反復しない。
+    }
+    public sealed class GraphicsImageExportUseLease : IDisposable
+    {
+        public GraphicsExportedImage Value { get; }
+        public ValueTask RetireAsync();
+        public void Dispose(); // 固定owner上だけ。batch移管後は呼出し側から返さない。
+    }
+    public sealed class GraphicsExecution : IDisposable
+    {
+        // 一回claimしたpreparedで全epochを順次Prepare/Record/Submit/Waitする。
+        // 成功時は必要commandを退役し、export/useが保持するownerは残す。
+        // 取消しでも受理済仕事とownerはsessionに残る。
+        public ValueTask ExecuteAsync(CancellationToken cancellationToken);
+        public ValueTask RetireAsync();
+        public GraphicsRecoveryState Recovery { get; }
+        public void Recover(GraphicsDeviceRetirementProof proof);
+        public void Dispose();
+    }
 }
~~~

- **template**: GraphicsPipelineTemplate<TContext, A, O>は同じcontextのIGraphicsPlanSourceを実装する。RenderGraphの簡易Invokeは同frameのIGraphicsStageContextだけを供給し、それ以上の能力を要求するtemplateを受け取らない。複合contextでは型付きfactoryを渡すDeclareを使う。factory/processorは公開契約であり、外部作者も同じ宣言・検証を通す。DeviceをCPU可読にせず、Deviceを含むbundleも再帰的に制限し、Graphics能力のviewから宣言を追加する。

## 検討した代替案

- 独立した実行器をadapterで接続する: 既存の実装境界を保てるが、効果実装、資源配置、table確定、完了判定の分散が残るため選ばない。

## 結果と影響

GraphicsDeviceSessionの同じ台帳へ宣言とownerを集め、frameの実行権を最初のawait前に一回だけ消費する。全体構造を先に固定し、実GPU完了を挟む区間ごとに準備・実行し、独立画像は実行前の予約と成功後の使用leaseで保持する。

- **混合計画の受入条件**: Host root→Declare→symbolic final→Export→Executeの順で、Declare中にGPU awaitも実Host読出しも起きないことを確認する。初期CPUとDownload後CPUの双方をdeferし、実GPU完了→Download Host公開→CPU Adjust→Upload→次Prepareを一回のframe claimで進める。非plannable Graphics stageのBuild失敗、eager Core経路のprocessor開始前拒否、freeze後の未知pass/kernel拒否とchecked予約を検証する。
- **失敗の受入条件**: 部分prepare/record失敗、後続区間失敗、待機取消し、送信受理不明、device世代退役、export/cache eviction、cleanup再試行を検証する。frame.ExecuteAsyncの二度目・同時呼出し・手動Compileとの競合、失敗/取消し後の再実行拒否と正常完了後の新frame取得も検証する。
- **短い通常exportの受入条件**: 最終epochのsymbolic outputをframe.ReserveImageExportで実行前にroot化・保持予約し、一回のExecute成功後だけAcquireUseできる。予約返却後も独立useが保持され、AcquireImage(use)成功時のみ既知metadataと使用権がbatchへ移る。失敗・取消し・受理不明時は未回収ownerと予算をsessionに残す。
- **独立exportの受入条件**: 後段epochの最終出力をPrepare前に予約し、初期preparedから独立ownerを取得できる。初期Prepareと実行claimは各一回、後段準備はその実行内で進み、GPU完了/command退役前のValueを拒否する。AcquireUse後に元exportを返しても内容を保持し、表示batchへの一回移管・incoming access/state/version一致・consumer退役後の返却とsource回収を確認する。通常ImportImageでも状態情報欠落・未知状態を拒否する。

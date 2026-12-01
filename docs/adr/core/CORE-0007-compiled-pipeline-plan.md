# ADR-CORE-0007: 実入力から独立した型付きコンパイル結果を定める

- 状態: 採用
- 日付: 2026-11-30
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`

## 背景

CPU処理の作者は、構築方法に依存しない検証済みの結果を保存し、新しい入力で評価したい。基準コミットには一般Pipelineの実装がなく、関数の接続だけでは型付きの依存順・要求上限・回収を共通化できない。

## 決定

builder.Compileは実入力を含まない不変のCompiledPipelinePlanを返す。これは検証済みDAGと実行方法を所有する公開abstract基底であり、呼出しごとの入力と評価結果とは別の寿命を持つ。特殊なサービスを必要としないCPU処理にも同じ結果形式を使う。

### 利用者の変更前・変更後

変更前は同じ整数変換を関数で呼ぶ。変更後は作者Stageをコンパイルし、新しい入力を別の呼出しに束縛する。incrementは入力へ1を加えるIStage<IPipelineContext, int, int>、contextsは空のIPipelineContextを貸すfactoryとする。

~~~csharp
// 変更前: アプリの関数。
int output = input + 1;
~~~

~~~csharp
using Lumyte.Pipelines;

using var builder = new PipelineBuilder<IPipelineContext, int>(
    new PipelineBudget(8, 4096, 2, 1), new("int", 1, "int32", 1, 4));
using CompiledPipelinePlan<IPipelineContext, int, int> plan =
    builder.Compile(builder.Input.Then(increment));
using var firstRun = await plan.PrepareAsync(contexts, 10, ct);
using PipelineResult<int> first = await plan.ExecuteAsync(firstRun, ct);
using var secondRun = await plan.PrepareAsync(contexts, 20, ct);
using PipelineResult<int> second = await plan.ExecuteAsync(secondRun, ct);
int a = first.Value;  // 11
int b = second.Value; // 21。firstの入力・scope・leaseを再利用しない。
~~~

正常時の解放を示す。取消し・例外時にも開始済みの処理をdrainしてからcontextとownerを返し、cleanup失敗はRetireAsyncで再試行する。生存中の結果を持つplanのDisposeは拒否する。

### 共通builderと成功時の所有移管

CPUの通常入口は具象PipelineBuilderのconstructorである。Input、Port、Stage、Then、InvokeからCompileへ進み、別host、runtime、deviceを必須にしない。内部graph補助はpassiveなmetadataに留める。

- **配置**: 基盤のStage・値・予算・definition・visitor・edgeを先に定め、相互参照するbuilderとPortは共通結果と同じ境界に置く。templateと即時形式はその境界だけを使う。
- **状態**: Created→Declaring→Compiling→CompiledまたはFailedSealed。Compile入口の最初のawait前にatomic claim/freezeする。既取消token・検証失敗も権利を消費し、追加・再Compileを拒否する。
- **成功移管**: metadata、lease、不変capture、保持context、予約とIRを一度だけcompiled planの私有台帳へ移管する。以後のbuilder.Dispose/RetireAsyncは非所有であり、plan・旧宣言値・出力予約を失効させない。Executeはbuilderの生存もDispose済みも要求しない。
- **失敗所有**: compile前Disposeは所有captureだけを返し、borrowを解放しない。部分失敗の未返却ownerはbuilderまたはbackend sessionの到達可能台帳へ残す。RetireAsyncは移管前の失敗cleanupだけを再試行し、成功済返却を繰り返さない。
- **世代**: 宣言identityと世代はcompiled stateへ継承し、旧値の予約・capture読取りを維持する。default/foreign/staleとfreeze後書込みを拒否し、metadataは読み取り専用となる。
- **拡張**: protected virtual CompileCore/CompileCoreAsyncはCore検証済PipelineProgramを受ける。同期既定hookは内部CPU planを作り、非同期既定hookは同期hookへdispatchする。外部assemblyのbackendはoverrideして内部派生planを返す。friend/private呼出し、object IR、型名switch、新schedulerを必要としない。移管前のbackend capture回収はprotected DisposeUncompiledCore/RetireUncompiledCoreAsyncを通し、成功移管後には呼ばない。

### template挿入と最終解析

Invokeは基盤のIPipelineTemplateを受け、Core発行の不変解析snapshotを内部検証経路で取得する。任意の外部実装をfactoryの型名で信頼せず、検証済snapshotがない実装は拒否する。Core内部の共通解析表は具象template型を参照しない。外部backendは同じCore builderのInvokeを使い、公開visitorは検査・lowering用とする。公開ImportTemplateはtemplate閉鎖と競合しないatomic pinを取得し、発行programの自己参照がそのpinを所有する。取り込み後はprivateなpinned payloadだけからlowerし、public template.VisitやDispose済flagへ再依存しない。失敗したimportは追加分をrollbackする。発行前の未完了cleanupはtemplateの共有台帳に保持しpublic template.RetireAsyncで再試行できる。発行済programを取得した後の失敗はcaller builderがprogramを台帳へ保持しpublic program/builder.RetireAsyncで再試行する。borrowしたtemplateをconsumerが勝手にDisposeして自己参照を奪わない。

- **再配置**: 事前計算slot mapからnode/producer/invocation identityを毎挿入freshに発行する。一builder内の同template二回挿入も別instanceとし、instance内forkのproducer共有は保持する。元Portをbuilder間で直接渡さない。
- **再利用**: exact factoryと不変解析情報だけを共有する。templateのDescribe解析を挿入ごとに繰り返さず、processorのCreateは各compiled planの所有権が確定した時に行う。
- **境界照合**: templateのInputDescriptionに対しschema identity/version・layout・payload型・maximumElements/bytesを挿入rootと照合する。異なる形式や広い上限は拒否し、暗黙に古いDescribe結果を使わない。明示的な再Buildは別specializationとなる。
- **最終Compile**: templateを不透明なRun callbackへ潰さず全nodeと直接Stageを同じIRに集め、cross-instance edge、全体予算と最適化を検証する。実入力authority/provenance/admissionは各Prepareで再検査する。
- **挿入transaction**: Invokeは元graphのnode/slot map/producer identity・metadata pin・node/bytes予約のcheckpointを取ってから追加する。途中失敗は追加分だけをtransactional rollbackし、既存の直接Stageや別templateを変更しない。未返却cleanup ownerとその予約だけはbuilderの到達可能台帳へ残し、public builder.RetireAsyncで再試行する。rollback自体が成立しなければFailedSealedへ移し、追記・Invoke・Compileを全て拒否する。TemplateBuilder.Invokeも同じ契約である。
- **保持**: 成功Invokeがmetadataと不変artifact leaseの共有参照をpinする。template.Dispose後も既存consumerは有効で、新Invokeだけ拒否する。Compile成功でpinをplanへ一度移管し、builder.Dispose後もplanは有効。base constructorはprogramから独立pinを取得し、呼出し側のprogram自己参照は移管完了後Disposeする。planの最後のpin返却失敗はplan台帳に保持し、public plan.RetireAsyncで再試行する。失敗時はbuilderの到達可能台帳へ残しRetireAsyncで回収する。

### 結果に固定する情報

コンパイラーはrootからoutputまでの閉じた有向非循環グラフを検証し、読み取り専用の結果へ固定する。

- **型と所属**: 入力root、各出力slot、node identity、型付きproducer edge、分岐と合流、トポロジカル順序を保持する。edgeは発行元planと世代を含み、Indexだけで同一視しない。公開constructorのないedgeもdefault・foreignを検証する。
- **作者の値**: visitorで受け取ったexact factoryと不変captureを保持する。1〜6入力の順番を保存し、DescribeとCreateに同じfactoryを使う。processorは再入可能で、呼出し状態を可変fieldへ保存しない。
- **検証**: 不正な出力、未定義producer、循環、異なるbuilderのport、型・context能力不足、変更済み定義、非有限上限をCompileで拒否する。Compileはbuilderをsealし、その後の追加・二回Compileを拒否する。低水準compilerの外部definitionも信頼せず全edgeを検証して取り込む。通常Invokeは専用template契約だけを受け、raw definitionを受けるoverloadは設けない。
- **要件**: 各nodeのStageInputDescriptions、StageRequirements、schema identity/version、layoutとextentの一般的な記述、OutputMaxElements、checked保持量を固定する。拡張要件は不変で有限とし、型付きconsumerが解釈できない要件は受入れ時に拒否する。Coreはbackendクラス名による分類をしない。
- **実入力との分離**: Compileは入力値を読み込まない。schemaなし入力にはMaxInputElementsを要求し、各呼出しのadmissionで実個数と全opaque子を最初のprocessor前に検査する。各出力もactual <= compiledを公開前に照合する。
- **遅延値**: 評価値はprogramに格納しない。非同期I/OをawaitするCPU Stageも、producerがdata-readyになってから実行できる。Coreは特定サービスの完了を推測せず、必要能力を明示したfactoryとbindingを使う。新しいscheduler、暗黙のTask.Run、ThreadPool配送は導入しない。

### 公開consumerの境界

別assemblyのconsumerはInputEdgeとOutputEdgeを入口に、Visitからcaptured factoryとtyped edgeを受け取り、DescribeNodeでコンパイル済み要件を取得できる。NodeOfはそのplanの出力edgeだけを受け、rootにはnodeがない。visitor順はトポロジカル順とし、forkの共有producerを一度だけ通知する。Visitはprocessorを起動せず、閉じた構造を追加・書換えない。

検査やcompiler内部loweringはこの読み取り専用境界を使う。実行はplan自身が所有し、利用者へ別executorへの変換を要求しない。opaque値の許可は正確なbinding authorityと再帰bundle契約によって決まり、型名のreflectionやサービス探索では決めない。

### 共通の二段階実行とbackend拡張

Prepareは入力snapshot・invocationごとのcontext bindingとauthorityを検証し、actual <= compiledと全opaque子の所属を確認して有限予約と既知資源を準備する。実CPU Stage評価、native Submit、Presentは行わない。最初のpayloadがCPU結果に依存しても、閉じた有限recipeとslotだけをadmitし、ExecuteでCPU評価後にそのslotを埋める。

- **実行方法**: Core assemblyのinternal sealed CompiledCpuPlanが既定実装となる。別assemblyのbackendはprotected constructorと必須hookをoverrideし、型付きPreparedPipelineRun派生へ入力・binding・固有状態を保持する。Coreはbackendのbackend固有型を参照せず、共通object payloadや型名switchを持たない。hookは共通admission/claimを迂回せず、PublishResultで結果ownerを共通台帳へ移管する。公開visitorは任意の検査・compiler内部lowering用であり、利用者に別の公開実行結果への変換を要求しない。
- **runと一回権**: Prepare成功ごとに新しい参照型runを発行し、Core発行plan identityと世代へ束縛する。null/default相当・foreign/wrong plan・失効世代はExecute前に拒否する。Prepared→Claimed→Completed/Failed/Canceledのatomic claimを最初のawait前に行い、競合・重複を拒否する。既取消tokenもclaimを消費し、失敗・取消し後の再送信を許さない。実行前Disposeは予約を取消し、以後のExecuteを拒否する。
- **再利用と予算**: Reusableは別入力・別bindingのfresh runを許す。SingleUseは一回のPrepare admissionで権利を消費し、失敗時も再使用しない。基底は全instanceの自由な再実行を約束しない。MaxInFlightには準備中・生存prepared・queued/in-flight・未返却結果を含め、retained bytesも同台帳へ課金する。結果scopeが返るまで依存・bindingをpinする。
- **回収**: 公開run以前の部分Prepare失敗もplan/sessionが失敗ownerを台帳に保持する。Execute開始後のrun Disposeやwait取消しは実仕事のabort/完了証明ではない。全開始taskをdrainし、必要な実完了までownerを保持してから結果を公開する。失敗時に結果を偽造しない。Disposeはlive run・queued/in-flight・結果/export pin・cleanup未完了で拒否する。RetireAsyncは新規admissionを閉じ、未実行runの予約を取消し、開始済み仕事をdrainして未完了cleanupだけを再試行する。信頼できる完了証明がないownerは保持し、有限時間の強制freeをしない。

### metadataとrunを別assemblyへ渡す経路

CoreのPipelineProgram.Compileはdefinition visitorの全arity・exact factory・edge所属・循環・schema/有限上限を検証し、読み取り専用snapshotを発行する。builder.Compileはこのprogramをinternal CPU派生へ渡し、別assemblyのbackend compilerも同じprogramをprotected base constructorへ渡す。基底constructorはprogramの検証済上限がplanのbudgetへ収まることも照合する。基底のInputEdge/OutputEdge/NodeCount/Visit/NodeOf/DescribeNodeは保持したprogramへ委譲し、派生が別の未検証metadataを注入する経路はない。programの再利用可能な定義metadataと、planの実行方法・run所有権を区別する。

CoreはPrepareのadmissionでtyped PipelineRunContextとroot ValueLeaseをmintし、PrepareCoreへ渡す。Coreはcontexts.Bind(run.Admission)でper-runのServicesとauthorityを束縛し、rootと全opaque子を実効果前に検証する。PrepareCoreはこのAdmission/Services/Inputで既知予約を行い、Stage評価とAdmission.Publishは拒否する。Prepare終了時にadmission scopeを閉じるが、bindingはdrain/結果pinまで保持する。Prepare中のOpenNodeは拒否する。ExecuteCoreへは同じrunとpreparedを明示して渡す。backendはOpenNodeで検証済nodeのscopeを開き、per-run contexts.Bind(Lifecycle)のServicesとCore発行leaseをexact processor.EvaluateAsyncへ渡す。Read/Publishはrun/node/scope/世代/producer・authorityを検証し、node Disposeでscopeを閉じる。閉じたnodeの出力lease自体は同runの後続nodeと最終公開へ保持できるが、旧LifecycleでRead/Publishはできない。

PublishResult(run, finalOutput, owner)はExecute中の正確なrun、program.OutputEdgeの最終producer、出力型と上限を再検証し、既に閉じたnodeのleaseと必要依存・bindingを結果scopeへ移管する。foreign runのlease・二重公開・失敗run・異なるoutput producerを拒否する。currentRun、AsyncLocal、reflection、object stateやconsumer castを使わず、同時runの出力を暗黙の現在値へ結び付けない。Prepare失敗前のrunとownerもCore台帳へ登録済みとする。

~~~text
definition → CoreのPipelineProgram.Compile（型・所属・要求上限の検証snapshot）
 → compilerがinternal派生を生成（base constructorへprogramを渡す）
 → public CompiledPipelinePlan
 → Prepare: Core発行run/root lease → Admission/Servicesのbinding・検証 → PrepareCore(run)
 → Execute: 同runの一回claim → ExecuteCore(run, prepared)
 → OpenNode → exact processor.EvaluateAsync(Lifecycle, Services, input leases)
 → node scope閉鎖 → PublishResult(run, finalOutputLease, owner) → 結果scope
 → 結果/run返却 → plan退役（独立export pinは最終consumer返却まで保持）
~~~

以下はCPUと外部backendに共通の内部override本文の例である。programとprocessorは同じexact factoryからcompilerが作り、nodeはprogram.NodeOf(program.OutputEdge)で得る。複数入力も各arityのtyped leaseを同じscopeへ渡す。

~~~csharp
// internal derived ExecuteCoreAsync(run, prepared, ct) 内。consumerはこの型を取得しない。
ValueLease<O> output;
using (var invocation = run.OpenNode(node))
{
    output = await processor.EvaluateAsync(invocation.Lifecycle,
        invocation.Services, run.Input, ct);
}
return PublishResult(run, output, retainedOwner);
~~~

### 契約と API 差分

基準実装に存在しない追加宣言である。一般のStage、graph、typed visitorと予算を用い、Compileの戻り値を共通実行基底へ固定する。IPipelineという別名の結果interfaceは追加しない。

~~~diff
 namespace Lumyte.Pipelines
 {
+    public abstract class CompiledPipelinePlan<TContext, A, O> : IDisposable where TContext : class
+    {
+        protected CompiledPipelinePlan(PipelineProgram<TContext, A, O> program,
+            PipelineBudget budget, PipelineReusePolicy reusePolicy);
+        // compilerが明示したclosed binding。未束縛なら短縮Prepareは拒否。
+        protected CompiledPipelinePlan(PipelineProgram<TContext, A, O> program,
+            PipelineBudget budget, PipelineReusePolicy reusePolicy,
+            IPipelineContextFactory<TContext> closedContexts, A closedInput);
+        public ValueTask<PreparedPipelineRun<O>> PrepareAsync(CancellationToken cancellationToken = default);
+        protected PipelinePlanIdentity Identity { get; }
+        public PipelineReusePolicy ReusePolicy { get; }
+        protected abstract ValueTask<PreparedPipelineRun<O>> PrepareCoreAsync(
+            PipelineRunContext<TContext, A, O> run, CancellationToken cancellationToken);
+        protected abstract ValueTask<PipelineResult<O>> ExecuteCoreAsync(
+            PipelineRunContext<TContext, A, O> run, PreparedPipelineRun<O> preparedRun,
+            CancellationToken cancellationToken);
+        protected abstract ValueTask RetireCoreAsync();
+        protected PipelineResult<O> PublishResult(PipelineRunContext<TContext, A, O> run,
+            ValueLease<O> finalOutput, IDisposable retainedOwner);
+        public ValueTask<PipelineResult<O>> ExecuteAsync(PreparedPipelineRun<O> preparedRun,
+            CancellationToken cancellationToken = default);
+        public PipelineEdge<A> InputEdge { get; }
+        public PipelineEdge<O> OutputEdge { get; }
+        public int NodeCount { get; }
+        public void Visit(IPipelineDefinitionVisitor<TContext> visitor);
+        public PipelineNodeIdentity NodeOf<T>(PipelineEdge<T> output);
+        public CompiledStageDescription DescribeNode(PipelineNodeIdentity node);
+        // admission・binding・有限予約だけ。CPU評価・Submit・Presentは行わない。
+        // 実値依存の準備はExecute内で既知slotへ補完する。
+        public ValueTask<PreparedPipelineRun<O>> PrepareAsync(IPipelineContextFactory<TContext> contexts,
+            A input, CancellationToken cancellationToken = default);
+        public ValueTask RetireAsync();
+        public void Dispose();
+    }
+    // Core compilerが検証してsnapshot化。public constructorなし。外部backendも同じ公開compilerを使う。
+    public sealed class PipelineProgram<TContext, A, O> : IDisposable where TContext : class
+    {
+        public static PipelineProgram<TContext, A, O> Compile(
+            IPipelineDefinition<TContext, A, O> definition,
+            PipelineValueDescription inputDescription, PipelineBudget budget);
+        // Core発行の解析snapshotだけを取り込み、挿入境界/予算を照合して再配置。Describeは再計算しない。
+        public static PipelineProgram<TContext, A, O> ImportTemplate(
+            IPipelineTemplate<TContext, A, O> template,
+            PipelineValueDescription inputDescription, PipelineBudget budget);
+        // importの自己参照を一回返す。base planの独立pinは失効させない。
+        // 最後の所有artifact返却失敗は同programへ保持しRetireAsyncで再試行。
+        public void Dispose();
+        public ValueTask RetireAsync();
+        public PipelineEdge<A> InputEdge { get; }
+        public PipelineEdge<O> OutputEdge { get; }
+        public int NodeCount { get; }
+        public void Visit(IPipelineDefinitionVisitor<TContext> visitor);
+        public PipelineNodeIdentity NodeOf<T>(PipelineEdge<T> output);
+        public CompiledStageDescription DescribeNode(PipelineNodeIdentity node);
+    }
+    // Core発行。公開constructorなし。入力leaseとnode scopeはこのrunだけへ束縛。
+    public sealed class PipelineRunContext<TContext, A, O> where TContext : class
+    {
+        public PipelinePlanIdentity PlanIdentity { get; }
+        // Prepare中だけ有効なroot admission scopeと正確なper-run binding。
+        // root/opaque入力検証と既知予約用。Stage評価・出力Publishには使わない。
+        public StagePreparationContext Admission { get; }
+        public TContext Services { get; }
+        public ValueLease<A> Input { get; }
+        // Execute中だけ。program所属nodeと既知input producerを検証してscopeを開く。
+        // exact factoryのprocessorへ渡すLifecycleと、per-run factory.BindのServicesを貸す。
+        public PipelineNodeInvocation<TContext> OpenNode(PipelineNodeIdentity node);
+    }
+    // CoreがOpenNodeで発行。public constructorなし。
+    public sealed class PipelineNodeInvocation<TContext> : IDisposable where TContext : class
+    {
+        public StagePreparationContext Lifecycle { get; }
+        public TContext Services { get; }
+        public void Dispose(); // scopeを閉鎖。binding/ownerの実返却はdrainと結果pinに従う。
+    }
+    public enum PipelineReusePolicy { Reusable, SingleUse }
+    public readonly record struct PipelineUnit;
+    public readonly struct PipelinePlanIdentity; // Core発行。公開constructorなし。
+    public abstract class PreparedPipelineRun<O> : IDisposable
+    {
+        protected PreparedPipelineRun(PipelinePlanIdentity planIdentity);
+        public PipelinePlanIdentity PlanIdentity { get; }
+        protected abstract void ReleaseReservations();
+        public void Dispose(); // 実行前は予約を取消し、開始後はplanがownerを保持。
+    }
+    // plan発行。不正・foreign・stale identityをDescribeNodeで拒否。
+    public readonly struct PipelineNodeIdentity;
+    public sealed class PipelineResult<T> : IDisposable
+    {
+        // 有効な結果scopeのCPU可読値だけ。opaqueはauthorityの宣言viewを使う。
+        public T Value { get; }
+        public ValueLease<T> Lease { get; }
+        public ValueTask RetireAsync(); // 未完了ownerを保持して再試行可能。
+        public void Dispose(); // 未完了cleanup・使用中は拒否。暗黙waitなし。
+    }
+    public class PipelineBuilder<TContext, TInput> : IDisposable where TContext : class
+    {
+        public PipelineBuilder(PipelineBudget budget, PipelineValueDescription inputDescription);
+        public Port<TContext, TInput> Input { get; }
+        // 二入力/三入力ともedgeとfactoryを型付きで保持し、framework tupleへの型消去はしない。
+        public Port<TContext, O> Stage<A, O>(IStage<TContext, A, O> stage, Port<TContext, A> input);
+        public Port<TContext, O> Stage<A, B, C, O>(IStage<TContext, A, B, C, O> stage,
+            Port<TContext, A> a, Port<TContext, B> b, Port<TContext, C> c);
+        public Port<TContext, O> Stage<A, B, O>(IStage<TContext, A, B, O> stage,
+            Port<TContext, A> a, Port<TContext, B> b);
+        public Port<TContext, O> Stage<A, B, C, D, O>(IStage<TContext, A, B, C, D, O> stage,
+            Port<TContext, A> a, Port<TContext, B> b, Port<TContext, C> c, Port<TContext, D> d);
+        public Port<TContext, O> Stage<A, B, C, D, E, O>(IStage<TContext, A, B, C, D, E, O> stage,
+            Port<TContext, A> a, Port<TContext, B> b, Port<TContext, C> c, Port<TContext, D> d, Port<TContext, E> e);
+        public Port<TContext, O> Stage<A, B, C, D, E, F, O>(IStage<TContext, A, B, C, D, E, F, O> stage,
+            Port<TContext, A> a, Port<TContext, B> b, Port<TContext, C> c, Port<TContext, D> d, Port<TContext, E> e, Port<TContext, F> f);
+        public Port<TContext, O> Invoke<A, O>(IPipelineTemplate<TContext, A, O> template,
+            Port<TContext, A> input);
+        public CompiledPipelinePlan<TContext, TInput, O> Compile<O>(Port<TContext, O> output);
+        public ValueTask<CompiledPipelinePlan<TContext, TInput, O>> CompileAsync<O>(
+            Port<TContext, O> output, CancellationToken cancellationToken = default);
+        protected PipelineBudget Budget { get; }
+        protected virtual CompiledPipelinePlan<TContext, TInput, O> CompileCore<O>(
+            PipelineProgram<TContext, TInput, O> program);
+        protected virtual ValueTask<CompiledPipelinePlan<TContext, TInput, O>> CompileCoreAsync<O>(
+            PipelineProgram<TContext, TInput, O> program, CancellationToken cancellationToken);
+        // 所有中のcaptureだけ。成功移管後は呼ばない。失敗ownerは同台帳へ残す。
+        protected virtual void DisposeUncompiledCore();
+        protected virtual ValueTask RetireUncompiledCoreAsync();
+        public ValueTask RetireAsync();
+        public void Dispose();
+    }
+    public sealed class Port<TContext, T> where TContext : class
+    {
+        public Port<TContext, O> Then<O>(IStage<TContext, T, O> stage);
+        public Port<TContext, O> Then<B, O>(IStage<TContext, T, B, O> stage,
+            Port<TContext, B> b);
+        public Port<TContext, O> Then<B, C, O>(IStage<TContext, T, B, C, O> stage,
+            Port<TContext, B> b, Port<TContext, C> c);
+        public Port<TContext, O> Then<B, C, D, O>(IStage<TContext, T, B, C, D, O> stage,
+            Port<TContext, B> b, Port<TContext, C> c, Port<TContext, D> d);
+        public Port<TContext, O> Then<B, C, D, E, O>(IStage<TContext, T, B, C, D, E, O> stage,
+            Port<TContext, B> b, Port<TContext, C> c, Port<TContext, D> d, Port<TContext, E> e);
+        public Port<TContext, O> Then<B, C, D, E, F, O>(IStage<TContext, T, B, C, D, E, F, O> stage,
+            Port<TContext, B> b, Port<TContext, C> c, Port<TContext, D> d, Port<TContext, E> e, Port<TContext, F> f);
+    }
 }
~~~

StageRequirements.OutputMaxElementsの既定値0は空出力だけを許す。scalar作者も1を指定し、動的metadataは有限の上限を指定する。組込scalarのroot記述は型と有限固定サイズから作る。PipelineUnitの明示記述はnew PipelineValueDescription("core.unit", 1, "unit", 1, 0)で、要素数1・保持bytes 0の閉じた入力を表す。独自入力はbuilder constructorのinputDescriptionへschema/layoutを指定する。schemaなしmetadataも有限layout記述とIImmutablePipelineInput、MaxInputElementsを要求する。空文字列によるschema省略はscalar以外では拒否し、任意objectを入出力の型消去表現として使わない。

## 検討した代替案

- 定義interfaceをコンパイル結果と呼ぶだけにする: 記述量は少ないが、検証済みproducer・順序・要求上限をconsumerへ渡せない。
- 毎回の入力と不変programを同一objectへ保存する: 呼出しは短いが、同時評価と新入力の所属が混ざる。入力はPrepareAsyncの独立引数とする。

## 結果と影響

構築方法と実行サービスから独立した結果を先に確定できる。consumerは公開visitorと要件記述で閉じたprogramを読み、評価は毎回新しいrunで進む。

- **受入条件**: 同じprogramを異なるCPU入力へ適用し、入力と結果leaseを混ぜない。fork/join、1〜6入力、foreign edge、循環、上限超過、freeze後変更、cross-run lease、await失敗時の全drainとcleanup再試行を確認する。
- **検証範囲**: 型付きの参照モデルのコンパイルは公開形状の検査に限る。完全なDAG実装、全サービスの統合や実行時の成立を文書だけで認定しない。

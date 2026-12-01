# ADR-CORE-0008: 専用ビルダーから事前解析済みテンプレートを作る

- 状態: 採用
- 日付: 2026-11-30
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`

## 背景

CPU変換を繰り返す作者は、型付き接続とfactoryを保存し、不変の解析を入力ごとに繰り返さずCPU/GPUの構築へ渡したい。基準コミットには一般Pipelineの実装がなく、手書きの関数合成では再利用する算法と実行ownerの寿命を区別する契約がない。

## 決定

PipelineTemplateBuilder.Buildは専用の不変PipelineTemplateを返す。templateはDAGとDescribeの事前解析済metadataを保持し、CPU/GPUのPipelineBuilder.Invokeへ渡した後で全体をCompileし、共通CompiledPipelinePlanだけがPrepare/Executeを所有する。

### 利用者の変更前・変更後

変更前と変更後は同じ整数へ1を加える。変更後のAddは作者がcaptureした定数をfactoryへ固定し、毎回の入力をfieldへ保存しない。

~~~csharp
// 変更前: アプリの純粋関数。
int first = 10 + 1;
int second = 20 + 1;
~~~

~~~csharp
using Lumyte.Pipelines;

var budget = new PipelineBudget(8, 4096, 2, 1);
var description = new PipelineValueDescription("int", 1, "int32", 1, 4);
var source = new PipelineTemplateBuilder<IPipelineContext, int>(budget, description);
using PipelineTemplate<IPipelineContext, int, int> template = source.Build(source.Input.Then(new Add(1)));
source.Dispose(); // Build済templateは有効。
using var builder = new PipelineBuilder<IPipelineContext, int>(budget, description);
var output = builder.Invoke(template, builder.Input);
template.Dispose(); // 成功Invokeのpinが保持。cleanup失敗はtemplate.RetireAsyncで再試行。
using CompiledPipelinePlan<IPipelineContext, int, int> plan = builder.Compile(output);
builder.Dispose(); // 成功移管済planは有効。
var contexts = new EmptyContexts();
using var firstRun = await plan.PrepareAsync(contexts, 10, ct);
using var first = await plan.ExecuteAsync(firstRun, ct);
using var secondRun = await plan.PrepareAsync(contexts, 20, ct);
using var second = await plan.ExecuteAsync(secondRun, ct);
Console.WriteLine((first.Value, second.Value)); // (11, 21)

sealed class Add(int amount) : IStage<IPipelineContext, int, int>,
    IStageFactory<IPipelineContext, int, int>
{
    public IStageFactory<IPipelineContext, int, int> Factory => this;
    public StageRequirements Describe(StageInputDescriptions inputs)
        => new(16, []) { OutputMaxElements = 1 };
    public IStageProcessor<IPipelineContext, int, int> Create(StageBuildContext build)
        => new Processor(amount);
    sealed class Processor(int amount) : IStageProcessor<IPipelineContext, int, int>
    {
        public ValueTask<ValueLease<int>> EvaluateAsync(StagePreparationContext lifecycle,
            IPipelineContext services, ValueLease<int> input, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return ValueTask.FromResult(lifecycle.Publish(checked(lifecycle.Read(input) + amount)));
        }
        public void Dispose() { }
    }
}
sealed class EmptyContext : IPipelineContext;
sealed class EmptyContexts : IPipelineContextFactory<IPipelineContext>
{
    public IPipelineContextBinding<IPipelineContext> Bind(StagePreparationContext lifecycle)
        => new Binding();
    sealed class Binding : IPipelineContextBinding<IPipelineContext>
    {
        public IPipelineContext Services { get; } = new EmptyContext();
        public IStageLifecycleAuthority? Authority => null;
        public void Dispose() { }
    }
}
~~~

ctは呼出し側のCancellationTokenとする。正常解放順を示し、失敗時にも開始済み仕事をdrainし結果/runを返してからplanを退役する。planの再実行は「compiled plan再利用」であり、templateの実行ではない。

### 構築・事前解析・全体コンパイルの順序

~~~text
PipelineTemplateBuilder.Input/Stage/Then/Invoke(existingTemplate)
 → Build(output): 検証・Describe・正規化・seal
 → PipelineTemplate（不変の事前解析済表現と挿入remap recipe）
 → CPU/GPU PipelineBuilder.Invoke(template, typedRoot)
 → 全体Compile → CompiledPipelinePlan
 → PrepareAsync(contexts, 実入力) → ExecuteAsync(run) → PipelineResult
~~~

Buildは閉じたDAG、default/foreign port、循環、context能力、payload型、1〜6入力順序とexact factoryを検証する。トポロジカル順、fork/join、slot map、入出力記述、schema identity/version、layout、有限extentと最大個数、checked保持量、Describeによる不変要求上限を一度計算し、Core検証済PipelineProgram相当の正規化不変IRと挿入recipeへ保存する。裸のdefinitionの改名ではない。

| 項目 | Buildで固定 | 全体Compile以後へ残す理由 |
| --- | --- | --- |
| 構造・型・factory・Describe上限 | topo/fork/join、slot map、exact factoryと形式上限 | 挿入rootの形式と上限は毎回照合する |
| instance/producer identity | 再配置規則 | 同一template二回もfreshである必要がある |
| 複数templateと直接Stageの最適化 | 各内部nodeの解析 | 全体edge、融合候補と資源aliasは合成後しか分からない |
| 実資源・ROI・barrier・viewport | 不変の要求式のみ | frame内容・入力所属・resource versionが必要 |
| native PSO/device cache | Coreには固定しない | backendのdevice世代/layout/artifact版のkeyと寿命が別 |

BuildはEvaluate、per-run binding生成、native Submit、Prepare/Executeを呼ばない。processorのCreateをtemplate保持のために行わず、compiled planごとの所有に残す。定数畳込みは明示的に純粋と指定した演算だけに限定し、任意Stage.Evaluateを最適化として実行しない。全Stage融合やwrite順変更、速度向上は保証しない。

### 所属と寿命

- **builder**: Created→BuildClaimed/Sealed→TemplateまたはFailedSealed。Build開始時にatomic claimし失敗・取消しも再Build/追記を拒否する。成功で不変captureの共有所有を移し、source.Disposeはtemplateを失効させない。部分失敗ownerは到達可能台帳に残してRetireAsyncで未完了cleanupだけを再試行する。
- **template**: public constructorを持たずBuild発行だけとし、不変metadataの同時読取りを許す。runtime入力、frame資源、native device、run状態と実行ownerを保持しない。不変artifactのleaseだけを必要に応じ共有保持する。
- **consumer**: 成功Invokeが内部共有参照をpinし、template.Disposeは新規挿入を閉じるだけで既存builder/planを無効化しない。Disposeと競合するInvokeはatomicなpin取得が成功した場合だけ成立し、閉鎖後は拒否する。Compile成功の一回移管と失敗台帳を守り、共有ownerを二重解放しない。run/result/退役の順序とReusable CPU/SingleUse GPUを変更しない。
- **自己参照と最終返却**: templateはBuild時の自己参照を一つ所有する。Dispose/RetireAsyncは新規pinを閉じ、その自己参照を一回だけ返す。再Disposeは参照数を再減算せず、最後の返却で失敗したcleanupだけを再試行する。最後の参照を返す主体だけが独立所有の不変artifact leaseを解放し、foreign/borrowed artifactをDisposeしない。自己参照が最後なら失敗ownerはtemplateに残りpublic template.RetireAsyncで再試行する。consumerが最後ならbuilder/program/planの同じ到達可能台帳へ残り、それぞれpublic RetireAsyncで再試行する。成功済返却を繰り返さず、失敗ownerと予約を捨てない。
- **挿入失敗**: TemplateBuilder.Invokeも追加node・slot/producer・pin・予約だけをrollbackする。rollback不能時はFailedSealedとして追記とBuildを拒否し、既存graphと失敗cleanupをRetireAsyncまで到達可能に保つ。
- **予算**: Buildと各挿入の前にPipelineBudgetのnode/bytesを予約する。無制限cacheを作らず、一般bundle深さ16・子総数64とdirectory全走査を維持する。

### 契約と API 差分

基準コミットに対応Core APIはない。CPU専用templateはdevice/session/runtimeなしで直接newできる。専用builderは通常builderを公開継承せず、内部の型付き構築補助だけを共有する。Input/Port/Thenの実所属はtemplate builderのownerであり、通常builderのportと混ぜない。

~~~diff
 namespace Lumyte.Pipelines
 {
+    public sealed class PipelineTemplate<TContext, A, O> : IPipelineTemplate<TContext, A, O>, IDisposable
+        where TContext : class
+    {
+        public PipelineValueDescription InputDescription { get; }
+        public PipelineValueDescription OutputDescription { get; }
+        public PipelineEdge<A> InputEdge { get; }
+        public PipelineEdge<O> OutputEdge { get; }
+        public int NodeCount { get; }
+        public CompiledStageDescription DescribeOutput<T>(PipelineEdge<T> output);
+        public void Visit(IPipelineDefinitionVisitor<TContext> visitor);
+        public void Dispose(); // 自己参照を一回返し新規pinを閉鎖。成功挿入済みpinは維持。
+        public ValueTask RetireAsync(); // 未返却の最後の所有artifactだけ再試行。consumerを強制解放しない。
+    }
+    public sealed class PipelineTemplateBuilder<TContext, TInput> : IDisposable where TContext : class
+    {
+        public PipelineTemplateBuilder(PipelineBudget budget, PipelineValueDescription inputDescription);
+        public Port<TContext, TInput> Input { get; }
+        // ThenはInput/Stageが返すPortを通じて同じtemplate ownerへ追加する。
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
+        public PipelineTemplate<TContext, TInput, O> Build<O>(Port<TContext, O> output);
+        public ValueTask RetireAsync();
+        public void Dispose();
+    }
 }
~~~

基盤の反変IPipelineTemplateとtyped visitorを通常builderも使うため、通常builderから具象templateへ先行参照しない。payloadはinvariant、contextだけが正当に反変である。templateとtemplate builderにはPrepare/Executeも実行planを返すCompileもない。

## 検討した代替案

- CompiledPipelinePlanをtemplateの変数名で表す: 型追加は少ないが、算法と実行ownerが分離しない。専用Build結果を通常builderへ渡す。
- raw definitionを保存し挿入ごとに解析する: 保存は簡単だが不変Describe/DAG解析を繰り返す。事前解析済metadataを保持する。
- templateごとに独立Executeする: 内部を隠せるが、全体資源最適化とproducer依存を失う。同じIRへ展開する。

## 結果と影響

作者は専用builderから得た専用型をCPU/GPU builderへ渡せる。実行は共通planへ収束し、不変事前解析と実入力・全体依存の検証を区別できる。

- **受入条件**: BuildでDescribeは一度、Evaluate/Submit/Createはゼロ。同templateの二回挿入でfresh identityと内部fork共有を保ち、schema/版/layout/上限違反を拒否する。Build後source.Dispose、Invoke後template.Dispose、Compile後builder.Disposeでも既存consumerが動き、CPUの10/20から独立runで11/21を返す。
- **検証範囲**: 参照モデルのcompiler形状とcounterは性能測定ではない。完全DAG、arity2〜6 runtime、native cleanup、pixel、AOTと速度は別の受入検証を要する。

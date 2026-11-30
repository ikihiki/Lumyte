# ADR-CORE-0007: 不変の算法をテンプレートとして一度コンパイルする

- 状態: 採用
- 日付: 2026-11-30
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`

## 背景

CPU変換を繰り返す作者は、接続とfactoryを保存しながら、入力だけを毎回差し替えたい。基準コミットには一般Pipelineの実装がなく、手書きの関数合成ではコンパイル済み要件と呼出しの所有scopeを区別する契約がない。

## 決定

templateは不変definitionから一度BuildしたCompiledPipelinePlanの利用形態とする。新しいtemplateクラスで同じ結果を包まず、呼出しごとの入力をPrepareAsyncの引数へ分離する。

### 利用者の変更前・変更後

変更前と変更後は同じ整数へ1を加える。変更後のAddは作者がcaptureした定数をfactoryへ固定し、毎回の入力をfieldへ保存しない。標準ライブラリのStage実装を新設する例ではない。

~~~csharp
// 変更前: アプリの純粋関数。
int first = 10 + 1;
int second = 20 + 1;
~~~

~~~csharp
using Lumyte.Pipelines;

var g = new PipelineGraph<IPipelineContext, int>();
var definition = g.Complete(g.Input.Then(new Add(1)));
using var host = new PipelineBuildHost(new PipelineBudget(8, 4096, 2, 1));
using CompiledPipelinePlan<IPipelineContext, int, int> template = host.Build(definition);
var contexts = new EmptyContexts();
using var firstRun = await template.PrepareAsync(contexts, 10, ct);
using var first = await template.ExecuteAsync(firstRun, ct);
using var secondRun = await template.PrepareAsync(contexts, 20, ct);
using var second = await template.ExecuteAsync(secondRun, ct);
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

ctは呼出し側のCancellationTokenとする。例は正常解放順を示す。失敗時にはhostとcontextをdrain・回収まで保持し、cleanup失敗は同じ台帳のRetireAsyncで再試行する。

### 定義・コンパイル・呼出しの順序

~~~text
型付きStageと不変capture → Graph/Then/Complete
 → Build（閉じたDAG・要件・processorを一度固定）
 → CompiledPipelinePlan（再利用するtemplate）
 → PrepareAsync(contexts, 新しい入力) → PreparedPipelineRun（評価なし） → plan.ExecuteAsync(run) → PipelineResult
 → 結果返却 → plan返却 → host返却
~~~

- **固定する値**: 接続、exact factory、不変定数、node identityと要求上限である。実入力、binding、scope、ValueLease、評価結果は保存しない。
- **型の保持**: TContextと入出力はBuildからPrepareAsyncまで同じ型を保つ。payloadはinvariantで、能力のないcontextや異なる出力型へ暗黙変換しない。
- **挿入**: 算法を別graphへ展開する場合は元definitionをGraph.Invokeへ渡す。同graphへproducerを付け直し、別runの結果leaseを接続しない。compiled planを未検証のdefinitionへ逆変換しない。
- **共有と寿命**: 複数runで共有するprocessorは再入可能とし、呼出し状態をfieldへ残さない。入力admissionと出力の上限・provenance検証は毎回行う。全結果と開始済み処理の回収までplanを保持する。

Prepareではprocessorを呼ばず、ExecuteだけがEvaluateAsyncを呼び実際の加算を行う。副作用を伴うStageも同じ順序とし、Prepare時点では結果を公開しない。

### 契約と API 差分

基準コミットには対応するCore APIがない。変更後はPipelineGraph.Complete、PipelineBuildHost.BuildとCompiledPipelinePlan.PrepareAsyncとExecuteAsyncの組合せを使う。template専用の公開型・別compiler・入力を隠すInvoke overloadは追加しない。例のAddとEmptyContextsはアプリの実装であり、Core公開APIの追加ではない。

## 検討した代替案

- 独立したtemplate結果型を新設する: 用途は明示できるが、同じ不変programと評価境界を二重に宣言する。共通結果の変数名と利用形態で表す。
- 一度評価した結果を入力差替えで再利用する: 呼出しは短いが、run・scope・結果寿命を混ぜる。不変programだけを再利用する。

## 結果と影響

CPUだけの変換も、構築を一度行い毎回新しい入力で評価できる。再利用は結果cacheや全Stageの高速化を意味しない。

- **受入条件**: 10と20から11と21を得て、同じcompiled planでもrunとleaseが独立する。入力を保持した可変processorを使わず、cross-run leaseと使用中Disposeを拒否する。
- **検証範囲**: 小さな参照モデルで共通公開形状を検査できるが、完全なDAG・非同期失敗回収の実装完了を意味しない。

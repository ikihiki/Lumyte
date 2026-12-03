# ADR-CORE-0010: Executionに統合した型付きCPUパイプライン構築を独立させる

- 状態: 採用
- 日付: 2026-12-01
- 更新日: 2026-12-03
- 基準コミット: `dbc0fbdba78c95e599e6c8d5d1a0b44312b34ef8`

## 背景

型付きCPU処理を依存で接続する利用者は、異種の中間値と条件分岐を構成しながら、配送・受付・停止を既存Executionに任せる必要がある。基準コードのJobGraphBuilderは共有入力とUnit結果の依存を扱い、CompiledPipelinePlanは外部実行器の開始・終了通知を扱うが、異種の値を接続するCPU専用の構築APIではない。

基準コミットの src/Core/Lumyte.Execution/JobGraphBuilder.cs、CommandPort.cs、WorkflowPort.cs と、src/Core/Lumyte.Pipelines/CompiledPipelinePlan.cs を比較元とする。[ADR-CORE-0003 の非同期workflow](CORE-0003-execution-and-jobs.md#非同期workflowジョブ)、[ADR-CORE-0004 の受付](CORE-0004-consistent-execution-entry-points.md#決定)、[ADR-CORE-0005 の論理制御](CORE-0005-single-use-compiled-pipelines.md#論理制御と実作業の所有権)を継続し、それらの上に独立した構築層を追加する。

## 決定

Lumyte.Pipelines.ExecutionにCPU専用の型付きbuilderを置き、依存と条件を直接構築したCompiledPipelinePlanへ変換する。実作業はIExecutionModuleとして宣言する既存のCPU commandとworkflowだけに配送し、汎用planにbuilderを追加せず、独自schedulerも作らない。専用のCPUテンプレートbuilderで不変の処理定義を確定し、通常builderへの挿入と、Declare前に登録した定義からの一回実行instance生成を可能にする。

### 利用者の変更前・変更後

変更前は接続済みのCommandPortを個別にawaitし、中間値を利用側で渡せる。次は基準コミットの実在APIによる「整数へ1を足して文字列へ変える」操作である。引数のportは、呼び出し側の既存moduleがCPU仕事として登録し、Runningのruntimeへ接続済みとする。handlerの登録と実装は省略し、addは入力+1、formatは整数の文字列化を行う。

~~~csharp
using System.Threading.Tasks;
using Lumyte.Execution;

static async ValueTask<string> BeforeAsync(CommandPort<NumberCommand, int> add,
    CommandPort<NumberCommand, string> format, int input)
{
    int value = await add.ExecuteAsync(new NumberCommand(input));
    return await format.ExecuteAsync(new NumberCommand(value));
}
readonly record struct NumberCommand(int Value);
~~~

変更後はCPU専用moduleのbuilderに型付きの値を渡す。次は今回追加するAPIの例であり、CpuExampleHostは後述するアプリ側の固定thread用補助コードである。各例は独立した呼び出し範囲として実行する。

~~~csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using Lumyte.Execution;
using Lumyte.Pipelines;
using Lumyte.Pipelines.Execution;

var cpu = new CpuPipelineModule("cpu");
using var builder = cpu.CreateBuilder<int>("format-number");
var increment = builder.Stage("increment", builder.Input, static value => value + 1);
var text = builder.Stage("format", increment,
    static value => value.ToString(System.Globalization.CultureInfo.InvariantCulture));
using var program = builder.Build(text);
builder.Dispose(); // 生成したprogramは有効なまま。
var host = new CpuExampleHost(cpu, CpuExecutionMode.ThreadPool);
try { Console.WriteLine(host.Observe(program.ExecuteAsync(10))); } // "11"
finally { host.Stop(); }
~~~

### テンプレートによる定義の再利用

同じ処理を入力だけ変えて繰り返す場合は、構造を保持するtemplateと、一回分の可変実行状態を分ける。templateを実行したり、実行済みprogramをResetしたりしない。

**基準コードで可能な再利用**は次の不変論理metadataの共有である。これはsrc/Core/Lumyte.Pipelines/PipelineTemplate.csとCompiledPipelinePlan.csの実在APIで、型付きCPU入力・slot・private endpointを結び付けるfactoryではない。型付きCPU templateの登録と、Running中に入力を変えたinstance生成は基準コードにはない。

~~~csharp
var metadata = new PipelineTemplate(
    [new PipelineStageDefinition(new LogicalStageKey("input")),
     new PipelineStageDefinition(new LogicalStageKey("add-one"))],
    [new PipelineDependency(0, 1)]);
using var first = new CompiledPipelinePlan(metadata);
using var second = new CompiledPipelinePlan(metadata);
// 論理状態は別々だが、型付きCPU処理の配線とExecution配送は別途必要。
~~~

本ADRの通常builderだけを使う代替案では、同じStageを複数のprogramへDeclare前に構築する。一回実行programの再実行権は増やさず、次のtemplate登録で定義の共有と実行状態の生成を分離する。

**変更後の提案API**では、一度BuildしたCpuPipelineTemplateを登録する。次は同じ整数変換を二回行う例で、後掲のCpuExampleHostだけをアプリ側補助として使う。CpuTemplateBinding.CreateInstanceはDeclare完了後の型付き状態生成であり、moduleやportの追加登録ではない。

~~~csharp
using var source = new CpuPipelineTemplateBuilder<int>("increment");
var next = source.Stage("add-one", source.Input, static value => value + 1);
using CpuPipelineTemplate<int, int> template = source.Build(next);
var cpu = new CpuPipelineModule("cpu");
using CpuTemplateBinding<int, int> binding = cpu.RegisterTemplate("increment", template);
var host = new CpuExampleHost(cpu, CpuExecutionMode.Cooperative);
try
{
    foreach (int input in new[] { 10, 20 })
    {
        using CompiledCpuPipeline<int, int> instance = binding.CreateInstance();
        Console.WriteLine(host.Observe(instance.ExecuteAsync(input))); // 11, 21
    }
}
finally { host.Stop(); }
~~~

通常builderにもInvokeで挿入できる。以下は前の例とは別の構築範囲であり、runtimeのconstructorより前に完了する。二つのInvokeは別の呼び出し箇所を作るためadd-oneは二回動く。片方の結果を二入力Stageへ二度渡せば、そのproducerだけを共有できる。

~~~csharp
using var source = new CpuPipelineTemplateBuilder<int>("increment");
using var template = source.Build(source.Stage("add-one", source.Input, static x => x + 1));
var cpu = new CpuPipelineModule("cpu");
using var builder = cpu.CreateBuilder<int>("twice");
var left = builder.Invoke("left", template, builder.Input);
var right = builder.Invoke("right", template, builder.Input);
using var program = builder.Build(builder.Stage("sum", left, right, static (a, b) => a + b));
var host = new CpuExampleHost(cpu, CpuExecutionMode.ThreadPool);
try { Console.WriteLine(host.Observe(program.ExecuteAsync(3))); } // 8
finally { host.Stop(); }
~~~

### 公開境界とAPI差分

比較元は基準コミットである。既存のExecutionと汎用Pipelinesの公開APIは変更せず、次の境界を追加する。lifecycleのIExecutionModuleメンバーと結果観測用のIValueTaskSourceメンバーは既存インターフェースの契約に従う。

~~~diff
+namespace Lumyte.Pipelines.Execution
+{
+    public sealed class CpuPipelineModule : IExecutionModule
+    {
+        public CpuPipelineModule(string name); // 空の名前は拒否。
+        public string Name { get; }
+        // Declareより前だけ。名前は破棄したbuilderについても再利用しない。
+        public CpuPipelineBuilder<TInput> CreateBuilder<TInput>(string programName,
+            PipelineBudget? budget = null);
+        // Declareより前だけ。templateをpinし、Declare時の固定endpoint登録を予約。
+        public CpuTemplateBinding<TInput, TOutput> RegisterTemplate<TInput, TOutput>(
+            string name, CpuPipelineTemplate<TInput, TOutput> template,
+            CpuTemplateOptions? options = null);
+    }
+    public readonly struct CpuValue<T>; // default・他builderの値を拒否。
+    public readonly struct CpuCondition; // defaultは条件なし。他builderの条件は拒否。
+    public readonly struct CpuBranch
+    {
+        public CpuCondition True { get; } // defaultのbranchは拒否。
+        public CpuCondition False { get; }
+    }
+    public sealed class CpuPipelineBuilder<TInput> : IDisposable
+    {
+        public CpuValue<TInput> Input { get; } // 論理入力nodeを一つ持つ。
+        public CpuValue<TResult> Stage<T, TResult>(string name, CpuValue<T> input,
+            Func<T, TResult> operation, CpuCondition condition = default);
+        public CpuValue<TResult> Stage<TLeft, TRight, TResult>(string name,
+            CpuValue<TLeft> left, CpuValue<TRight> right,
+            Func<TLeft, TRight, TResult> operation, CpuCondition condition = default);
+        public CpuValue<TResult> StageAsync<T, TResult>(string name, CpuValue<T> input,
+            Func<T, CancellationToken, ValueTask<TResult>> operation,
+            CpuCondition condition = default);
+        public CpuValue<TResult> StageAsync<TLeft, TRight, TResult>(string name,
+            CpuValue<TLeft> left, CpuValue<TRight> right,
+            Func<TLeft, TRight, CancellationToken, ValueTask<TResult>> operation,
+            CpuCondition condition = default);
+        public CpuBranch Branch(string name, CpuValue<bool> decision);
+        // 異なる二候補の終端を待ち、有効値がちょうど一つであることを要求する。
+        public CpuValue<T> Merge<T>(string name, CpuValue<T> left, CpuValue<T> right);
+        // templateを独立した呼び出し箇所として挿入。途中失敗は追加分だけを戻す。
+        public CpuValue<TOutput> Invoke<T, TOutput>(string name,
+            CpuPipelineTemplate<T, TOutput> template, CpuValue<T> input,
+            CpuCondition condition = default);
+        // 一回限り。出力の選択であり、他の宣言nodeを除去しない。
+        public CompiledCpuPipeline<TInput, TOutput> Build<TOutput>(CpuValue<TOutput> output);
+        public void Dispose(); // 未Buildなら放棄。生成済みprogramは失効しない。
+    }
+    // 実行slotを持たない型付き構築handle。default・他builderの値は拒否。
+    public readonly struct CpuTemplateValue<T>;
+    public sealed class CpuPipelineTemplateBuilder<TInput> : IDisposable
+    {
+        public CpuPipelineTemplateBuilder(string name, PipelineBudget? budget = null);
+        public CpuTemplateValue<TInput> Input { get; }
+        public CpuTemplateValue<TResult> Stage<T, TResult>(string name,
+            CpuTemplateValue<T> input, Func<T, TResult> operation,
+            CpuCondition condition = default);
+        public CpuTemplateValue<TResult> Stage<TLeft, TRight, TResult>(string name,
+            CpuTemplateValue<TLeft> left, CpuTemplateValue<TRight> right,
+            Func<TLeft, TRight, TResult> operation, CpuCondition condition = default);
+        public CpuTemplateValue<TResult> StageAsync<T, TResult>(string name,
+            CpuTemplateValue<T> input, Func<T, CancellationToken, ValueTask<TResult>> operation,
+            CpuCondition condition = default);
+        public CpuTemplateValue<TResult> StageAsync<TLeft, TRight, TResult>(string name,
+            CpuTemplateValue<TLeft> left, CpuTemplateValue<TRight> right,
+            Func<TLeft, TRight, CancellationToken, ValueTask<TResult>> operation,
+            CpuCondition condition = default);
+        public CpuBranch Branch(string name, CpuTemplateValue<bool> decision);
+        public CpuTemplateValue<T> Merge<T>(string name,
+            CpuTemplateValue<T> left, CpuTemplateValue<T> right);
+        public CpuTemplateValue<TOutput> Invoke<T, TOutput>(string name,
+            CpuPipelineTemplate<T, TOutput> template, CpuTemplateValue<T> input,
+            CpuCondition condition = default);
+        // 一回だけ確定。出力以外の宣言nodeも保持し、handlerは呼ばない。
+        public CpuPipelineTemplate<TInput, TOutput> Build<TOutput>(CpuTemplateValue<TOutput> output);
+        public void Dispose(); // 生成済みtemplateは有効。
+    }
+    public sealed class CpuPipelineTemplate<TInput, TOutput> : IDisposable
+    {
+        public string Name { get; }
+        public int StageCount { get; } // 論理入力・branch・mergeを含む。
+        // 新規Invoke/RegisterTemplateを閉じる。既存pinを失効させない。
+        public void Dispose();
+    }
+    public sealed record CpuTemplateOptions
+    {
+        public int MaxInstances { get; init; } = 1; // 正値のみ。登録時にsnapshot。
+    }
+    public sealed class CpuTemplateBinding<TInput, TOutput> : IDisposable
+    {
+        public string Name { get; }
+        public int MaxInstances { get; }
+        // Declare完了後だけ。容量枯渇はInvalidOperationException、閉鎖後は
+        // ObjectDisposedException。生成はroot受付成功を意味しない。
+        public CompiledCpuPipeline<TInput, TOutput> CreateInstance();
+        // 新規instance生成を閉じる。作成済みinstanceは継続して使える。
+        public void Dispose();
+    }
+    public sealed class CompiledCpuPipeline<TInput, TOutput>
+        : IDisposable, System.Threading.Tasks.Sources.IValueTaskSource<TOutput>
+    {
+        public string Name { get; }
+        public int StageCount { get; } // 入力・branch・mergeも含む。
+        // 受付拒否・取消でも実行権を消費。返り値を一度だけ観測する。
+        public ValueTask<TOutput> ExecuteAsync(TInput input,
+            CancellationToken cancellationToken = default);
+        // 送信前、または実際のroot結果を観測した後だけ許可。
+        public void Dispose();
+    }
+}
~~~

### 構築と登録の境界

builderは可変の構築専用オブジェクトで、StageやBuildではCPU処理を呼ばない。Buildは型付きslotと非公開の配送bindingを確定し、stage定義と依存辺から一回実行のCompiledPipelinePlanを直接作る。CpuValueは型を保ったmanaged値の所在を示し、object配列やmanaged参照のraw byte変換を使わない。

- **所属と名前**: program名はmodule内、stage名はprogram内で一意とする。Inputというstage名は論理入力nodeに予約する。defaultや他builderのCpuValue、他builderのCpuCondition、nullのoperationを拒否する。CpuConditionのdefaultだけは無条件を表す。
- **容量**: PipelineBudgetで入力node・branch・mergeを含むstage数、辺数、複数先行の制御点数を構築時に制限する。負の上限と、入力nodeを置けない容量を拒否し、追加時にも上限を超えて増やさない。
- **確定**: Buildは一回だけで、閉じたbuilderでの追加・再Buildを拒否する。選んだ出力と無関係な宣言nodeも実行対象に残る。Input自身を出力にでき、CPUの利用者handlerなしの恒等変換になる。
- **登録時刻**: 基準コミットのsrc/Core/Lumyte.Execution/ExecutionRuntime.csでは、constructor内で全moduleのDeclareを呼ぶ。CpuPipelineModuleはDeclare開始で構築を凍結し、すべてのbuilderがBuild済みまたはDispose済みであることを要求する。未確定builderが残る宣言は失敗し、そのmoduleを構築用へ戻さない。
- **集約**: Executionは同じ実装型のmoduleを二重登録できないため、一つのruntimeでは一つのCpuPipelineModuleに複数programを集約する。Declare後のCreateBuilderとmoduleに属する通常builderのstage追加・Buildは拒否する。runtime非依存のtemplate builderの構築を、別moduleのDeclareで凍結しない。

### 実行先、進行と結果観測

CPU専用であることは、任意の公開portを受け取って検査するのではなく、登録の構造で保証する。同期stageは非公開CommandPortとWorkTarget.Cpu、非同期stageは非公開WorkflowPortとしてDeclareする。各programにも全体を包む非公開root workflowを一つ登録する。owner port、別runtimeのWorkKey、Reflectionや公開registryを利用者へ要求しない。

1. ExecuteAsyncは入力をrootのcommand payloadとして一回送る。入力をroot開始前に別fieldへ保持しない。
2. rootへ入ったときのExecutionのSynchronizationContextを保持し、論理planの全Start要求をそこへPostする。rootからの合法な同runtime内workflow子投入として、非公開portのEnqueueを呼ぶ。
3. 実際のCPU処理は既存Executionが開始する。論理Input・Branch・Mergeは軽量な制御としてrootのcontext上で進める。独自ThreadPoolやTask.Runを追加しない。
4. 受付成功した子の終了通知もrootのcontextへ戻す。sourceのGetStatusを保存し、一回だけGetResultし、成功値を型付きslotに書いてから論理tokenを終端する。rootは全開始済み子と通知の排出まで生存する。
5. 公開の返り値は実際のroot sourceを観測するIValueTaskSource-backedのValueTaskとする。adapterはrootへ一回だけGetResultを委譲し、成功・失敗・取消のいずれでもfinallyでsourceとslot等のmanaged参照をclearする。

同期handlerは有限時間で返し、開始前の取消だけを配送層が抑止する。開始したhandlerの実際の結果を保ち、同期処理を途中で中断しない。StageAsyncは利用者tokenを受け取り協調的に取消し、通常のawaitの継続はExecutionに戻す。async void、切り離した作業や、Execution外へCPU継続を逃がすTask.Run等で実完了を代用しない。

### 分岐と値の合流

Branchは明示したbool値からTrueまたはFalseのportを選ぶ。非選択stageは汎用planの省略伝播で終端となり、外部完了を待たない。MergeはAnyの論理合流として、両候補の終端を待ってから値を選ぶ。最初の完了を採るWhenAnyではない。

有効値が一つならそれを返し、二つなら曖昧な合流として失敗する。同じCpuValueを二候補に渡すことも構築時に拒否する。どちらも省略された場合はMergeも省略され、最終出力が取得できなければ失敗とし、default値を成功結果にしない。一方、通常の二入力stageに同じCpuValueを二回渡すことは許す。依存辺は重複を除き、引数は二つとも保持するため、producerは一回だけ動く。

### 受付、停止、取消と所有権

rootと子は通常の受付容量を別々に使い、root一件が受理されたことは全子の予約成功を意味しない。子のQueueFullやNotRunningはtokenの失敗として通知し、取消拒否は取消として通知する。再試行のbusy loopや予約cleanup枠を隠して追加しない。Executionのpayload予算は、参照先bufferや型付きslot、callbackとdelegateを含む全managedメモリの総予算ではなく、有限の論理グラフ容量とは別である。

- **一回実行**: 同時送信、成功後、失敗後、取消後、受付拒否後の再ExecuteAsyncを拒否する。先にDisposeしたprogramも実行できない。
- **取消と失敗**: 利用者tokenは論理planの未開始通常stageを抑止し、開始済み子の実完了を待つ。sourceがCanceledの場合だけ取消に分類する。FaultedなOperationCanceledExceptionは元の例外を持つ失敗のまま伝え、最初の失敗を取消や後続の失敗で置き換えない。Taskへのasync中継でこの区別を再解釈しない。
- **runtime停止**: 未開始rootはCancelPendingで取消され得る。開始済みrootは既存workflow契約に従い、Quiescing中も子の投入と継続を完走できる。Stop(CancelPending)が論理plan内の全未開始nodeを取消すという契約ではない。
- **観測と破棄**: 受理済みrootは、実行中だけでなく完了済みでも結果未観測の間はDisposeを拒否する。実際のroot結果を一度観測するまで受付予約を保持し、観測後に参照をclearする。待機側のwrapperだけを取消しても観測や静止の代わりにならない。
- **借用**: managed入力・出力とoperationの参照先は借用し、IDisposableを自動で呼ばない。module.Stopもprogram、handler、runtimeを自動破棄しない。runtimeのPrepare・Start・Pump・Stopと借用データの同期は呼び出し側が所有する。

### テンプレートの構築、挿入と実行状態

テンプレートには不変の構造だけを置き、CPU値、進行状態、完了sourceは一回分のinstanceへ置く。

~~~text
CpuPipelineTemplateBuilder.Stage / Branch / Merge / Invoke
 → Build: 型・所属・DAG・容量を検査し、不変のCPU定義とPipelineTemplateを確定
 → A: CpuPipelineBuilder.Invoke → 呼び出し箇所ごとにremap → Build → 一回実行program
 → B: CpuPipelineModule.RegisterTemplate（Declare前）→ 固定endpointをDeclare
      → binding.CreateInstance（Declare完了後）→ 新slot / node / CompiledPipelinePlan
      → instance.ExecuteAsync(input) → root実完了と一度の結果観測 → instance.Dispose
~~~

- **定義の確定**: Buildは一回だけで、開始時点に追記を閉じ、失敗後も再Buildしない。型付きnode生成の定義、handler参照、入出力の対応、branch条件、依存辺、容量の値をsnapshotする。CpuTemplateValueは実行中のCpuSlotではない。構築中の値・条件の所属と名前の一意性は通常builderと同様に検査し、通常builderのCpuValueと混在させない。複数入力・出力はtyped recordまたはtupleをTInput/TOutputに用いる。
- **事前解析の範囲**: 基準コードのsrc/Core/Lumyte.Pipelines/PipelineTemplate.csでDAG検査と依存の整列を行い、各instanceはCompiledPipelinePlan(PipelineTemplate, budget)で新しい状態配列とqueueを作る。省略するのは同じ定義の再解析であり、instance生成の容量確認、型付きnode/slotの割当て、root/子のExecution受付は省略しない。無割当て、定数時間または処理結果cacheは保証しない。
- **挿入の意味**: Invokeはtemplate入力の代わりに、外側入力とconditionへ依存する型付きの呼び出し開始nodeを置く。これは入力値を転送するだけで、外側producerへconditionを後付けしない。identity templateでもこの開始nodeを出力にするため、非選択の呼び出し結果は利用不可となる。以降の全内部nodeはこの入力から到達することをBuildで検査する。到達性だけに依存せず、呼び出し開始nodeで確定した有効性を、出力と無関係な副作用nodeやMergeを含む全内部nodeの開始条件とのANDにする。MergeのAnyは候補の値選択だけに使い、この呼び出し単位のgateを迂回できない。loweringは開始nodeから全内部nodeへの依存とinstance内の呼び出し有効性検査を保持する。内部Anyの準備完了は別の制御nodeへ分け、実処理のnodeはその準備完了と呼び出し開始のAllで結ぶ。未選択ならCoreの条件依存による省略伝播でSkippedとなり、handlerを呼ばない。false portの完了を省略として扱ったり、dispatcherへ新しいSkip通知APIを要求したりしない。外側の条件が未確定の間にも内部handlerを開始しない。
- **挿入の隔離**: 内部slot・stage・branchの識別子を呼び出し箇所ごとにremapする。同じtemplateと入力への二回のInvokeは別の仕事で、内部producerは各呼び出し内で一度だけ動く。外側で結果handleを再利用したときだけ共有する。stageの表示名ではなく呼び出し箇所と内部indexを識別に使い、発行するLogicalStageKeyの衝突も挿入前に検査する。
- **入れ子と失敗**: TemplateBuilder.Invokeも同じ挿入契約を使う。取り込めるのは確定済みsealed型のtemplateだけで、可変builderや循環参照は受け付けない。remapした依存と追加する開始依存の同一tripleは一つへまとめる。展開後のnode・重複除去後の辺・制御点と開始nodeの追加分をchecked計数し、外側のPipelineBudgetを割当て前に確認する。挿入前にList/slot/name/予算/pinのcheckpointを取り、途中失敗は追加分だけを戻す。戻せない場合はFailedSealedとしてDispose以外の追記・Buildを拒否する。既存graphを壊して継続しない。

### 登録済みtemplateからの反復・並行実行

RegisterTemplateでDeclare前に定義を登録し、Declareで固定の配送口を一度だけ登録する。CreateInstanceはその登録を共有する別々の一回実行programを作る。通常のCreateBuilderとBuildは引き続きDeclare前の一回実行program構築であり、実行済みprogramの再ExecuteやResetは追加しない。

- **登録と識別**: binding名はmodule内の通常program名と同じ名前空間で一意にする。template自体はruntime非依存で、複数moduleへそれぞれDeclare前に登録できる。一つのbindingは一つのmodule/runtimeだけに属し、他のruntimeへ差し替えない。登録失敗では新しい名前予約・登録descriptor・pinだけを戻し、失敗したbindingを公開しない。Declare失敗で凍結したmoduleを再構築用には戻さない。
- **固定のendpoint**: 必要な内部変更は、登録時の不変node定義とinstanceごとのCpuNode/slotを分離することである。各private command/workflowのtyped payloadへinstance参照とstage identityを入れ、登録との所属一致を検査して、そのinstanceのslotへだけ結果を格納する。RegisterTemplate側がtyped portを所有し、freshなnodeはそのportを借用して自身をpayloadで指定する。共有endpointはmutable CpuNodeやlive slotをcaptureしない。nodeのcontext/completion、子sourceの観測状態、呼び出しgateもinstanceごとに生成して共有しない。root callback、子の完了通知、論理planのexecutorもすべてinstanceを指定し、他のinstanceへ通知を流さない。既存の公開Execution/Pipelines APIは変更せず、反射・object配列・新schedulerでこの接続を代用しない。
- **生成時刻**: CreateInstanceは登録先moduleのDeclare完了後に使える。Declare中は生成を拒否し、module内の全登録に成功してからDeclared状態を公開する。一部失敗ならFailedに固定し、既存bindingからの生成も拒否する。実行中runtimeでも、新たなDeclare/Configureやhandler登録なしに生成する。生成だけでは仕事を送らず、Running外のExecuteAsyncは既存のNotRunning等で失敗し、そのinstanceの一回実行権を消費する。停止中の投入を新queueへ隠して保留しない。
- **有限容量**: MaxInstancesは登録時に正値を検査しsnapshotし、既定値は1とする。CreateInstanceとbinding.Disposeを同じgateで直列化し、枠を確保してから状態を割り当てる。枠不足は待機・自動再試行せず失敗し、途中割当て失敗は追加した状態と枠を戻す。枠は未実行、実行中、完了後未観測、観測済み未Disposeも数える。instance.Disposeの成功で一度だけ返し、実行中・未観測結果によるDispose拒否では返さない。受付拒否や開始前取消で一回実行権を消費したinstanceも、Disposeするまでは枠を保持する。これはExecutionのroot/子のMaxCommands等とは別で、handlerが参照するbuffer全体のメモリ予算ではない。
- **結果と取消**: 各instanceは自身のCompiledPipelinePlan、型付きslot、ready/ended queue、取消登録、最初の失敗、root sourceを持つ。開始済み子の実完了と通知排出を待ち、root結果を一度観測するまでDisposeを拒否する。QueueFull/NotRunning、FaultedなOperationCanceledExceptionとCanceledの区別、最初の失敗、CancelPending中の開始済みrootの扱いは前掲の一回実行契約をそのまま適用する。一方の取消・失敗・結果観測が別instanceの状態や枠を操作しない。
- **借用の並行性**: TInputはExecuteAsyncごとに渡し、templateのfieldへ格納しない。中間値・出力はinstanceだけが保持して観測後にclearする。handlerとcapture参照はtemplateの不変構造から共有する借用品で、参照先のdeep immutabilityやthread safetyは保証しない。同じprogram内の別Invoke、別binding、別runtimeからも共有handlerを同時に呼び得る。MaxInstancesは一つのbinding内の枠数であり、handlerを世界全体で直列化しない。利用者はこれらの共有captureと入力参照の同期を所有する。CPU処理をTask.Run等へ移す理由にはしない。
- **閉鎖とpin**: template.Disposeは新しいInvoke/RegisterTemplateを閉じ、既存のcaller builder、nested template、bindingがatomicに取得した定義pinは有効なままとする。templateとbindingのDisposeは冪等にする。binding.Disposeは新規CreateInstanceを閉じるが、作成済みinstanceの実行や排出を妨げない。未観測結果を代わりに観測したり、呼び出し側のmanaged値やhandlerのIDisposableを自動破棄したりしない。固定のendpointはunregisterせずmodule/runtimeの登録lifetimeに残るため、閉鎖直後のhandler参照の全解放は保証しない。

並行性を使う場合はRegisterTemplateへnew CpuTemplateOptions { MaxInstances = 2 }を渡し、二つのinstanceを作って別の入力をExecuteAsyncへ渡す。両方の返り値をそれぞれ一度観測し、各instanceをDisposeしてから次の枠を使う。templateを別入力で再実行するために、同じCompiledPipelinePlan、slotやValueTask sourceをresetして使わない。

### 共通の固定threadホスト例

以下は例を動かすためのアプリ定義で、製品APIではない。Console用の固定threadから、未完了の結果を同期Waitせず、短いPumpを反復する。各例はこの型と前掲のusingを共有する。UIやBrowserではこの反復を占有せず、同じthreadの通常のevent loopのturnへPumpを接続する。

~~~csharp
sealed class CpuExampleHost
{
    public ExecutionRuntime Runtime { get; }

    public CpuExampleHost(CpuPipelineModule module, CpuExecutionMode mode,
        ExecutionOptions? options = null)
    {
        Runtime = new ExecutionRuntime([module]); // ここでDeclare、構築を凍結。
        Runtime.PrepareOnCurrentHost(OwnerPlacement.Host, mode, 1,
            options ?? new ExecutionOptions());
        Drain(Runtime.StartAsync());
    }

    public void Turn()
    {
        Runtime.PumpHostLifecycle(64, TimeSpan.FromMilliseconds(2));
        Runtime.PumpJobs(64, TimeSpan.FromMilliseconds(2));
        Thread.Yield();
    }

    public void Until(Func<bool> completed)
    {
        while (!completed()) Turn();
    }

    public T Observe<T>(ValueTask<T> result)
    {
        Until(() => result.IsCompleted);
        return result.GetAwaiter().GetResult(); // 実sourceを一度だけ観測。
    }

    public void Drain(ValueTask result)
    {
        Until(() => result.IsCompleted);
        result.GetAwaiter().GetResult();
    }

    public void Stop() => Drain(Runtime.StopAsync(ShutdownMode.CancelPending));
}
~~~

### 利用例1: 異種の値を直列につなぐ

Input(int) → increment(int) → format(string) は前掲の変更後のコードに対応する。stageの引数と結果の型を保ち、文字列化前に整数結果を観測して渡す。builderを破棄してもBuild済みprogramは実行できる。

### 利用例2: 共有producerを二入力で使い、例外の種類も保つ

Input → square → add(square, square) とする。failをtrueにすると、取消要求のないOperationCanceledExceptionを同期handlerが投げる例になる。完了後・観測前のIsCanceledはfalseのまま、同じ例外を失敗として観測する。

~~~csharp
var cpu = new CpuPipelineModule("cpu");
using var builder = cpu.CreateBuilder<int>("shared");
int calls = 0;
bool fail = false;
var original = new OperationCanceledException("domain failure");
var square = builder.Stage("square", builder.Input, value =>
{
    calls++;
    if (fail) throw original;
    return value * value;
});
var sum = builder.Stage("add", square, square, static (left, right) => left + right);
using var program = builder.Build(sum);
var host = new CpuExampleHost(cpu, CpuExecutionMode.Cooperative);
try
{
    var result = program.ExecuteAsync(3);
    host.Until(() => result.IsCompleted);
    bool canceled = result.IsCanceled;
    try { Console.WriteLine(host.Observe(result)); } // 18、callsは1。
    catch (OperationCanceledException error) when (ReferenceEquals(error, original))
    { Console.WriteLine(canceled); } // fail=trueでもfalse。
}
finally { host.Stop(); }
~~~

### 利用例3: 非同期の実完了まで消費側を開始しない

Input → delayed → format とする。外部のmanaged完了を待つ間はCPU枠を返し、gateを完了する前にformatを呼ばない。この例のTaskCompletionSourceは非同期結果の代用品で、別schedulerへのCPU配送ではない。

~~~csharp
var cpu = new CpuPipelineModule("cpu");
using var builder = cpu.CreateBuilder<int>("async");
var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var gate = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
var delayed = builder.StageAsync<int, int>("delayed", builder.Input, async (value, token) =>
{
    entered.SetResult();
    return value + await gate.Task.WaitAsync(token);
});
bool consumed = false;
var text = builder.Stage("format", delayed, value =>
{
    consumed = true;
    return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
});
using var program = builder.Build(text);
var host = new CpuExampleHost(cpu, CpuExecutionMode.Cooperative);
try
{
    var result = program.ExecuteAsync(7);
    host.Until(() => entered.Task.IsCompleted);
    Console.WriteLine(consumed); // false
    gate.SetResult(5);
    Console.WriteLine(host.Observe(result)); // "12"
}
finally { host.Stop(); }
~~~

### 利用例4: 真偽の両経路を型付きMergeで合流する

Input(bool) → Branch → (yes | no) → Merge とする。各反復で新しいprogramとruntimeを作り、trueとfalseをそれぞれ実行する。

~~~csharp
foreach (bool selected in new[] { true, false })
{
    var cpu = new CpuPipelineModule("cpu");
    using var builder = cpu.CreateBuilder<bool>("choice");
    CpuBranch branch = builder.Branch("branch", builder.Input);
    var yes = builder.Stage("yes", builder.Input, static _ => "yes", branch.True);
    var no = builder.Stage("no", builder.Input, static _ => "no", branch.False);
    using var program = builder.Build(builder.Merge("merge", yes, no));
    var host = new CpuExampleHost(cpu, CpuExecutionMode.Cooperative);
    try { Console.WriteLine(host.Observe(program.ExecuteAsync(selected))); }
    finally { host.Stop(); }
}
~~~

### 利用例5: 入力自身を出力とし、借用を維持する

Input → outputだけでも一回実行として扱う。streamの解放は呼び出し側が行い、programやmoduleは借用したstreamを閉じない。

~~~csharp
var cpu = new CpuPipelineModule("cpu");
using var builder = cpu.CreateBuilder<System.IO.MemoryStream>("identity");
using var program = builder.Build(builder.Input);
using var stream = new System.IO.MemoryStream();
var host = new CpuExampleHost(cpu, CpuExecutionMode.Cooperative);
try
{
    var output = host.Observe(program.ExecuteAsync(stream));
    Console.WriteLine(ReferenceEquals(stream, output)); // true
    Console.WriteLine(output.CanWrite); // true
}
finally { host.Stop(); }
~~~

### 利用例6: 一つのmoduleに複数programを登録する

二つのprogramを先にBuildしてから一つのruntimeを構築する。CpuPipelineModuleを二個登録する代わりに、同じmoduleへ集約する。

~~~csharp
var cpu = new CpuPipelineModule("cpu");
using var numbers = cpu.CreateBuilder<int>("number");
using var number = numbers.Build(numbers.Input);
using var strings = cpu.CreateBuilder<string>("length");
var length = strings.Stage("length", strings.Input, static value => value.Length);
using var text = strings.Build(length);
var host = new CpuExampleHost(cpu, CpuExecutionMode.ThreadPool);
try
{
    Console.WriteLine(host.Observe(number.ExecuteAsync(42))); // 42
    Console.WriteLine(host.Observe(text.ExecuteAsync("cpu"))); // 3
}
finally { host.Stop(); }
~~~

### 利用例7: CPU同時数1と容量不足を混同しない

CooperativeとThreadPoolの同時数1は同じ構築APIを使うが、前者はホストのPumpでCPU仕事を進める。後者ではPumpJobsを呼んでもCPU仕事をホストへ移さない。次はrootが通常command枠を一つ保持する間に子の受付容量が足りなくなる例であり、同時数1によるdeadlockとは区別する。

~~~csharp
foreach (var mode in new[] { CpuExecutionMode.Cooperative, CpuExecutionMode.ThreadPool })
{
    var cpu = new CpuPipelineModule("cpu");
    using var builder = cpu.CreateBuilder<int>("bounded");
    var value = builder.Stage("increment", builder.Input, static input => input + 1);
    using var program = builder.Build(value);
    var host = new CpuExampleHost(cpu, mode, new ExecutionOptions
    {
        MaxCommands = 1,
        MaxInFlightRuns = 1
    });
    try
    {
        try { host.Observe(program.ExecuteAsync(10)); }
        catch (ExecutionQueueFullException) { /* 子の拒否を全体の失敗として観測。 */ }
    }
    finally { host.Stop(); }
}
~~~

### 利用例8: 開始済みrootの停止と利用者取消を区別する

root開始 → delayed開始 → Stop(CancelPending) → delayed実完了 → successor と進める。cancelUserをtrueにすると利用者tokenが未開始successorを抑止するが、delayedの実完了前に全体を完了させない。

~~~csharp
var cpu = new CpuPipelineModule("cpu");
using var builder = cpu.CreateBuilder<int>("stop");
using var cancellation = new CancellationTokenSource();
var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var gate = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
var delayed = builder.StageAsync<int, int>("delayed", builder.Input, async (value, token) =>
{
    entered.SetResult();
    // この操作は取消を受けても、受理済みの外部完了を待つ。
    return value + await gate.Task;
});
var output = builder.Stage("successor", delayed, static value => value + 1);
using var program = builder.Build(output);
var host = new CpuExampleHost(cpu, CpuExecutionMode.Cooperative);
try
{
    var result = program.ExecuteAsync(1, cancellation.Token);
    host.Until(() => entered.Task.IsCompleted);
    ValueTask stopping = host.Runtime.StopAsync(ShutdownMode.CancelPending);
    bool cancelUser = false;
    if (cancelUser) cancellation.Cancel();
    gate.SetResult(40);
    try { Console.WriteLine(host.Observe(result)); } // 利用者取消なしなら42。
    catch (OperationCanceledException) { /* cancelUser=trueでも実完了後に観測。 */ }
    host.Drain(stopping);
}
finally { host.Stop(); }
~~~

## 検討した代替案

- **JobGraphだけを使う**: 共有入力とUnit依存には適切だが、異種の結果配線と選択値Mergeは利用側に残る。
- **個別portを手書きでawaitする**: 小規模な直列処理には十分だが、共有producer、分岐省略と結果の選択を毎回実装する必要がある。
- **汎用planへCPU builderを追加する**: 論理制御と配送先を結び付け、外部実行器だけを使う利用者にもExecutionへの依存を要求する。CPU専用assemblyへ分ける。
- **公開portやWorkKeyを受け取る**: 既存仕事を再利用しやすいが、CPU限定、同runtime所属とworkflow内投入の正当性を別途検査する境界が増える。非公開の登録を内包する。
- **実行済みprogramをResetする**: slot、取消、source tokenと未観測結果を誤共有しやすい。不変templateから別の一回実行instanceを作る。
- **Runningになってからmoduleへhandlerを追加する**: ExecutionのDeclare/Configure境界を変える。登録は先に固定し、private payloadでinstanceを指定する。
- **独自ThreadPoolとTask中継を作る**: Executionの受付、同時数、継続と停止を二重化し、root結果の状態を再解釈する。既存sourceとschedulerをそのまま使う。

## 結果と影響

利用者は一入力・二入力、共有producer、非同期処理、分岐とMergeを型付きで構成し、既存ExecutionのCooperativeとThreadPoolを選べる。汎用CompiledPipelinePlanの直接constructorと外部実行器の契約は維持し、CPU用の構築・登録・slot管理だけを独立させる。

通常builderのprogramは一回実行のままとする。同じ定義の反復には専用templateを用い、Declare前のInvokeまたはRegisterTemplateを選ぶ。登録済みbindingはDeclare後にも容量内で新しい一回実行instanceを作れる。runtimeの起動・pump・停止、返された結果の一回観測と借用managed値の同期は利用者に残る。一般のGPU schema、所有出力の自動解放、stage融合や全面的なメモリ容量保証はこの判断に含めない。

受け入れ条件は、各利用例に加えて、defaultと他builderの値・条件、名前重複、容量超過、未確定builderでのDeclare、Declare後の変更拒否、両候補有効・両候補省略のMerge、利用不可の最終出力を確認することである。rootと子のQueueFull・NotRunning、未開始root取消、FaultedなOperationCanceledExceptionの元の例外、最初の失敗、全開始済み子の静止、完了済み未観測rootのDispose拒否、観測後の参照clearと借用資源の生存も確認する。例のmanaged gateはnative deviceやGPUの実完了検証を代替しない。

テンプレートの受け入れ条件は、同一定義から異なる入力の逐次・並行instanceを実行してもslot・branch・取消・failure・sourceが混ざらないこと、共有producerと二回のInvokeを区別すること、identityと非選択Invoke、入れ子のremap、容量超過前の拒否・挿入rollbackを確認することである。Declare前後の登録/生成、MaxInstancesの競合と割当て失敗、実結果未観測のDispose拒否、観測だけでは枠を返さずDisposeで返すこと、template/binding閉鎖とpin取得の競合も確認する。新規生成の失敗や一方の受付拒否で定義自体を失効させず、Cooperative/ThreadPoolの通常受付・停止を使うことも対象とする。

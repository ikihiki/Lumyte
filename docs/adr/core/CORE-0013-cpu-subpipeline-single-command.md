# ADR-CORE-0013: 同期サブパイプラインを一つのCommand内に実行する

- 状態: 採用
- 日付: 2026-12-03
- 基準コミット: `630ef5157a353644574d5199d295f2a275d18b23`
- 変更関係: 独立した追加
- 変更元: [CORE-0010](CORE-0010-cpu-pipeline-execution-builder.md)のExecutionへのstage配送とCPU処理の契約
- 変更対象: 同期子のSingleCommandモード、構築時制約と実Command単位の保証
- 継続する判断: 型付き配線、一回実行、親の所有、有限容量、実Command完了と開始済み仕事のdrain

## 背景

利用者は子のNode構造を残したまま、一つのCPU Command内で実行することを指定したい。基準ソースのCpuNode.QueueとCpuWorkNode.Startは各処理を既存Executionへ配送するため、同じruntimeや一workerという指定だけでは一つのCommandを表せない。

この変更内の旧案は、子の処理Node自体を保持しつつ、親のdispatch Node配列へ専用CpuSingleCommandNodeを配置した。これは固定mainにあるAPIではない。採用案ではその専用Nodeを作らず、元のNode配列とscopeのEnvironment、Nodeではない境界フックへ責務を分離する。共通機構の内部コードと型付きplan APIはCORE-0011へ記載する。CPU固有Environmentとrunnerは内部実装である。

## 決定

Nodeには何を実行するかを残し、Environmentがどこで・どの経路で実行するかを選ぶ。子の開始フックが一つのCommandを投入し、そのhandler内で子専用Environmentを派生させる。終了フックは実Commandの結果を観測してから親へ出口を通知する。共有Environmentを入口で書き換えて出口で戻す方式にはしない。

### 利用者の変更前・変更後

基準mainで一つのCommandに同期処理をまとめる場合は、次のように一つのStageのdelegateへ記述する。usingはLumyte.Pipelines.Executionとし、ここでは構築部分を示す。

~~~csharp
var module = new CpuPipelineModule("before");
using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("before");
CpuValue<int> output = builder.Stage("combined", builder.Input, static x =>
{
    int a = x + 1;
    return a * 2;
});
using CompiledCpuPipeline<int, int> program = builder.Build(output);
~~~

変更後は子のNode構造を残してSingleCommandを指定できる。同変更内の旧専用Node方式からEnvironment方式への整理では、利用者のmode指定をさらに変更する必要はない。公開APIは既定PerStageと明示SingleCommandを維持する。次はnet10.0・ImplicitUsings有効のconsoleの完結した例で、Lumyte.Pipelines.Executionと下位assemblyを参照する。Cooperativeの同じホストスレッドで準備・pumpを行い、root結果を観測してから停止・Disposeする。上限と取消、所有の契約は後節に示す。

~~~csharp
using System.Diagnostics;
using Lumyte.Execution;
using Lumyte.Pipelines.Execution;

var module = new CpuPipelineModule("example");
using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("parent");
CpuValue<int> output = builder.SubPipeline(
    "batch",
    builder.Input,
    child =>
    {
        CpuValue<int> a = child.Stage("A", child.Input, static x => x + 1);
        return child.Stage("B", a, static x => x * 2);
    },
    executionMode: CpuSubPipelineExecutionMode.SingleCommand);
CpuValue<int> after = builder.Stage("after", output, static x => x + 100);
using CompiledCpuPipeline<int, int> program = builder.Build(after);
CpuSubPipelineInfo boundary = program.SubPipelines[0];
Console.WriteLine($"Logical={program.StageCount}, Dispatch={program.DispatchStageCount}");
Console.WriteLine($"Entry={boundary.EntryStage}, Exit={boundary.ExitStage}, Members={string.Join(",", boundary.Stages)}");
if (program.StageCount != 6 || program.DispatchStageCount != 3
    || boundary.EntryStage != 1 || boundary.ExitStage != 4
    || !boundary.Stages.SequenceEqual(new[] { 1, 2, 3, 4 }))
{
    throw new InvalidOperationException("Unexpected compiled structure.");
}

var runtime = new ExecutionRuntime([module]);
runtime.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.Cooperative, 1, new ExecutionOptions());
try
{
    ValueTask start = runtime.StartAsync();
    PumpUntil(() => start.IsCompleted);
    await start;
    ValueTask<int> result = program.ExecuteAsync(3);
    PumpUntil(() => result.IsCompleted);
    int value = await result;
    if (value != 108)
    {
        throw new InvalidOperationException("Unexpected execution result.");
    }

    Console.WriteLine($"Result={value}");
}
finally
{
    ValueTask stop = runtime.StopAsync();
    PumpUntil(() => stop.IsCompleted);
    await stop;
}

void PumpUntil(Func<bool> complete)
{
    var watch = Stopwatch.StartNew();
    while (!complete())
    {
        runtime.PumpJobs(64, TimeSpan.FromMilliseconds(2));
        if (watch.Elapsed > TimeSpan.FromSeconds(10))
        {
            throw new TimeoutException("Execution did not reach its terminal state.");
        }
    }
}
~~~

この例はLogical=6、Dispatch=3、Entry=1、Exit=4、Members=1,2,3,4、Result=108となる。入力3にAの+1、Bの*2、親afterの+100を適用する。整数indexはこの具体例の結果であり、一般の固定indexを約束するものではない。

### サブパイプライン共通機構との関係

Nodeを保持するコンパイル後の構造、型付きEnvironment plan、境界入口、派生Environment、実source観測後の終了通知は、[CORE-0011](CORE-0011-cpu-subpipeline-completion-boundaries.md)の「サブパイプラインとEnvironmentの実行契約」に集約する。具体的なC#実装抜粋と共通Pipelinesの公開APIも同節を正とする。

本ADRはその共通機構を使うSingleCommandの同期限定mode、開始済みbodyのdrain、実Command同一性とmode指定APIを定める。Environmentの共通契約を別定義しない。

### モード、失敗、所有の契約

- **同期限定**: SingleCommandの宣言全体でStageAsyncを拒否する。入力数1〜10、完了済みValueTask、未選択branch、templateのInvoke、nested scopeを含む。外部待ちが必要ならPerStageとする。同期delegate内で兄弟や外部の完了をブロックして待たない。
- **全終端**: 選択出力だけでなく未使用の同期副作用、identity、内部skipと入れ子も終端になるまで子を完了にしない。元のNodeが持つ型付きslotとdelegateを保持し、親の無関係な兄弟は親Environmentで進む。
- **非干渉**: 子に入っても共有親Environmentを上書きしない。終了時にglobal値を復元する方式ではなく、親参照と子の実Command leaseを持つscope値を渡す。例外・取消・skip後も他のbranch/instanceの配送先を変えない。同じ可変Nodeを並行または再入実行しない。
- **取消と障害**: 元の利用者tokenのidentityを維持し、親の障害は内部停止flagで未開始のinline callbackを抑止する。開始済み同期delegateは強制中断しない。障害優先・元例外の分類を維持する。
- **runtime停止**: Stop/CancelPendingは、既に開始したCommandのbodyをdrainする既存規則のままである。別途の利用者token取消や親障害がなければ、内部stageを途中で打ち切るruntime shutdown tokenを新設しない。
- **容量と構築**: 論理node/edge/controlのPipelineBudgetと深さ64の上限を維持する。Environment/境界表/private planの保持量も有限な定義から確保する。不正enum、非同期member、所属違い、名前や容量不足で親を部分変更しない。
- **寿命と再利用**: 元Node/slot/private plan/Environment/完了sourceは親instanceの所有下で、終了と実source観測を待ってclearする。templateの固定endpointを借用しても別instanceの入力・scope・完了状態は共有しない。入力とcaptureを自動Disposeしない。
- **スレッドと入力**: SingleCommand bodyはそのhandlerと同じ物理スレッドで動くが、任意ホストへの配置指定ではない。program/template/subpipelineの入口は一つの型付きaggregateのままで、Stageの直接入力数1〜10と混同しない。新runtime/scheduler/workerや再帰的な子root ExecuteAsyncを作らない。

### 公開API差分

固定mainに対して追加するmodeと観測は次の形とする。Environment、元Node配列、境界runnerはCPU統合assembly内の実装であり、利用者に任意のscheduler/port/ownerを渡す公開APIは増やさない。既存のconditionを第四引数とする呼び出しを残し、三builderで同じmode overloadを提供する。

~~~diff
 namespace Lumyte.Pipelines.Execution
 {
+    public enum CpuSubPipelineExecutionMode { PerStage = 0, SingleCommand = 1 }
     public sealed class CpuPipelineBuilder<TInput>
     {
+        public CpuValue<O> SubPipeline<A, O>(string name, CpuValue<A> input,
+            Func<CpuSubPipelineBuilder<A>, CpuValue<O>> configure,
+            CpuSubPipelineExecutionMode executionMode, CpuCondition condition = default);
     }
     public sealed class CpuPipelineTemplateBuilder<TInput>
     {
+        public CpuTemplateValue<O> SubPipeline<A, O>(string name, CpuTemplateValue<A> input,
+            Func<CpuSubPipelineBuilder<A>, CpuValue<O>> configure,
+            CpuSubPipelineExecutionMode executionMode, CpuCondition condition = default);
     }
+    public sealed class CpuSubPipelineBuilder<TInput>
+    {
+        public CpuValue<O> SubPipeline<A, O>(string name, CpuValue<A> input,
+            Func<CpuSubPipelineBuilder<A>, CpuValue<O>> configure,
+            CpuSubPipelineExecutionMode executionMode, CpuCondition condition = default);
+    }
+    public sealed class CpuSubPipelineInfo
+    {
+        public CpuSubPipelineExecutionMode ExecutionMode { get; }
+    }
     public sealed class CompiledCpuPipeline<A, O>
     {
+        public int DispatchStageCount { get; }
     }
     public sealed class CpuPipelineTemplate<A, O>
     {
+        public int DispatchStageCount { get; }
     }
 }
~~~

## 検討した代替案

- **専用SingleCommandNode**: 一括化を表せるが、処理Nodeの配列へ配送専用Nodeを置くため責務が混ざる。開始/終了フックとEnvironmentを使い、元Nodeを維持する。
- **共有Environmentの上書きと復元**: 入口/出口の記述は短いが、並行branchや別instanceへ実行方法が漏れる。scope専用の不変な派生Environmentを渡す。
- **外側planをそのままCommandからdrain**: 別threadが子のready処理を取り出すとCommand所有が崩れる。閉じたprivate planの実行権限を実Command handler内に保つ。
- **ThreadPool一worker、または一つのWorkflow**: 同じCommandの保証ではなく、非同期処理の直列awaitは独立branchの進行も変える。同期限定modeと既存Executionの一つの実Commandを区別する。

## 結果と影響

Nodeの処理・型付きslot・論理indexを保ち、配送方法だけをEnvironmentで選べる。境界表とdispatch metadataのloweringは残るため、コンパイルが何も変換しないという保証ではない。Environmentとフックのprivate state、終了source観測の責務が増える。

受け入れ条件は、元Node参照と全論理配列の保持、実Command同一性、兄弟と二instanceのEnvironment非干渉、nested親子関係、全終端と出力skip、async構築時拒否、容量rollback、取消/障害と終了hookの一回通知、結果観測とDisposeの確認である。公開の利用例をReleaseでコンパイル・実行し、既存sampleのEnvironment経路をstrict NativeAOTで実行してbrowser full trim publishも確認する。性能値、GPU送信や新しいowner配置を保証する判断ではない。

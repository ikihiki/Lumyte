# ADR-CORE-0009: 一回実行のコンパイル済みパイプラインで論理制御を分離する

- 状態: 採用
- 日付: 2026-12-01
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`

## 背景

複数の非同期処理を合流させる利用者は、開始条件、条件分岐、終了通知と失敗後の後始末を管理する必要がある。仕事の実行先とこの制御を一体化すると、同じ手順を異なる配送先で使う際にも、配送と進行状態を組み直すことになる。

基準コミットの src/Core/Lumyte.Execution/JobGraphBuilder.cs は、同じ runtime に所属する `WorkKey<TContext, Unit>` と範囲仕事を成功依存で接続する。src/Core/Lumyte.Execution/WorkflowPort.cs の ExecuteAsync は非同期 workflow の実完了を返す。いずれも利用できる既存機構だが、外部実行器から任意の終了通知を受け、真偽の出力と未選択経路の省略を伝播する論理制御だけのオブジェクトではない。

[ADR-CORE-0003 の実行契約](CORE-0003-execution-and-jobs.md#受付順序結果の契約)と[ADR-CORE-0004 の受付契約](CORE-0004-consistent-execution-entry-points.md#決定)を変更せず、独立した Lumyte.Pipelines を追加する。CPU と owner の配送を既存実行基盤から置き換える判断ではない。

## 決定

stage 定義と依存辺を constructor に渡し、開始前から一回分の状態を持つ CompiledPipelinePlan を直接作る。構築時に定義を検証・複製し、唯一の実行入口を ExecuteAsync とする。グラフは「何を、いつ開始できるか」を決め、借用した外部実行器の Start を呼ぶ。実行場所、device、queue、native 資源と実際の CPU 配送は外部実行器が管理する。

### 利用者の変更前・変更後

変更前にはアプリの C# 非同期関数で順序を記述できる。以下は基準コードが使用する BCL の ValueTask と await による既存の代替手段であり、存在しない旧 pipeline API ではない。アプリ定義の関数で 10 を生成して 11 へ変換する。

~~~csharp
using System;
using System.Threading.Tasks;

static async ValueTask<int> BeforeAsync(
    Func<ValueTask<int>> produce, Func<int, ValueTask<int>> increment)
{
    int value = await produce();
    return await increment(value);
}
int before = await BeforeAsync(() => new ValueTask<int>(10),
    value => new ValueTask<int>(value + 1)); // 11
~~~

変更後は同じ操作の順序をデータにし、実作業を外部実行器へ渡す。次の例と後続の例は今回追加する API の利用方法であり、基準コミットにある API ではない。AppState と AppExecutor は後述の共通補助コードで定義する。

~~~csharp
using System;
using Lumyte.Pipelines;

using var plan = new CompiledPipelinePlan(
    [
        new PipelineStageDefinition(new LogicalStageKey("produce")),
        new PipelineStageDefinition(new LogicalStageKey("increment"))
    ],
    [new PipelineDependency(0, 1)]);
var state = new AppState();
await plan.ExecuteAsync(new AppExecutor(), state);
Console.WriteLine(state.Value); // 11
~~~

### 公開境界と API 差分

比較元は基準コミットである。既存 API の削除・改名・保証変更はなく、次は追加する判断対象メンバーの抜粋である。stage ID は定義配列の添字、依存辺の向きは Before から After とする。構築だけで実行前の状態が揃い、実行用の別オブジェクトは作らない。

~~~diff
+namespace Lumyte.Pipelines
+{
+    public readonly record struct LogicalStageKey
+    {
+        public LogicalStageKey(string id); // 空・空白・null を拒否。default は無効。
+        public string Id { get; }
+    }
+    public enum PipelineCondition { Success, Always, True, False }
+    public enum PipelineJoin { All, Any }
+    public readonly record struct PipelineStageDefinition
+    {
+        public PipelineStageDefinition(LogicalStageKey key,
+            PipelineJoin join = PipelineJoin.All, bool cleanup = false);
+        public LogicalStageKey Key { get; }
+        public PipelineJoin Join { get; }
+        public bool Cleanup { get; }
+    }
+    public readonly record struct PipelineDependency
+    {
+        public PipelineDependency(int before, int after,
+            PipelineCondition condition = PipelineCondition.Success);
+        public int Before { get; }
+        public int After { get; }
+        public PipelineCondition Condition { get; }
+    }
+    public sealed class PipelineBudget
+    {
+        public int MaxStages { get; init; } = 65536;
+        public int MaxEdges { get; init; } = 262144;
+        public int MaxControls { get; init; } = 65536;
+    }
+    public sealed class PipelineTemplate
+    {
+        // 定義を検証・複製する。実行状態は持たない。
+        public PipelineTemplate(ReadOnlySpan<PipelineStageDefinition> stages,
+            ReadOnlySpan<PipelineDependency> dependencies, PipelineBudget? budget = null);
+        public int StageCount { get; }
+        public ReadOnlySpan<PipelineStageDefinition> Stages { get; }
+        public ReadOnlySpan<PipelineDependency> Dependencies { get; }
+        // next の添字を再配置。crossDependencies は結合後の全体添字。
+        public PipelineTemplate Concat(PipelineTemplate next,
+            ReadOnlySpan<PipelineDependency> crossDependencies = default,
+            PipelineBudget? budget = null);
+    }
+    public sealed class CompiledPipelinePlan : IDisposable
+    {
+        // 定義を検証・複製し、一回分の実行状態を確保する。
+        public CompiledPipelinePlan(ReadOnlySpan<PipelineStageDefinition> stages,
+            ReadOnlySpan<PipelineDependency> dependencies, PipelineBudget? budget = null);
+        // 検証済み不変定義を共有し、実行状態は新しく作る。容量は再検査する。
+        public CompiledPipelinePlan(PipelineTemplate template, PipelineBudget? budget = null);
+        public int StageCount { get; }
+        // executor は必須。一回限り。取消は未開始の通常 stage を抑止する。
+        public ValueTask ExecuteAsync<TContext>(IPipelineStageExecutor<TContext> executor,
+            TContext context, CancellationToken cancellationToken = default);
+        public void Dispose(); // 未開始・静止後だけ許可。実行中は拒否し、待機しない。
+    }
+    public interface IPipelineStageExecutor<TContext>
+    {
+        // 速やかに戻る。終了通知後の throw も全体の失敗とする。
+        // 通知前の throw はこの stage の終了を表し、外部作業を残してはならない。
+        // 受理済み外部作業があるなら throw せず、静止後に token で失敗を通知する。
+        void Start(LogicalStageKey key, int callSiteId, TContext context,
+            PipelineStageCompletionToken completion);
+    }
+    public readonly struct PipelineStageCompletionToken
+    {
+        public bool TryComplete(bool selectedPort = true);
+        public bool TryFail(Exception error); // null を拒否。
+        public bool TryCancel();
+    }
+}
~~~

PipelineBudget は MaxStages、MaxEdges、MaxControls の有限な上限を設定する。constructor は stage 数、辺数、複数先行を持つ制御点数を検査し、上限超過は InvalidOperationException、負の上限は ArgumentOutOfRangeException とする。無効な key や enum、範囲外の辺の添字、自己辺、重複する同一の Before・After・Condition、循環を実作業の開始前に拒否する。default の依存辺は 0 → 0 の自己辺なので拒否する。空グラフは許し、一回分の実行権を消費する。

入力配列の所有権は呼び出し側に残すが、constructor は定義の snapshot を保持する。constructor と Concat の呼び出し中は、呼び出し側が入力 span の背後の配列を変更せず安定させる。呼び出し終了後の元配列の変更は plan や template に反映しない。PipelineTemplate は不変の定義だけを保持し、その定義を複数の plan が共有しても、終端状態と合流の残数を共有しない。Concat は両入力を変更せず、新しい平坦な template を返す。結合時にも添字、重複、循環と容量を検査する。

### 論理制御と実作業の所有権

plan は stage の未開始・開始済み・終端状態、合流の残数、開始可能な stage の列と一回分の実行状態を所有する。実行中の context は型付きで外部実行器へ渡し、任意の host schema や異型結果の自動配線は要求しない。

- **何をするか**: LogicalStageKey は論理的な操作名であり、実行先を示さない。同じ key の複数呼び出しは callSiteId で区別する。
- **いつ始めるか**: 全先行 stage が終端になった時点で、All は全条件、Any は一つ以上の条件が成立すれば開始する。Any は最初に完了した枝だけを採る競争演算ではない。
- **どこで動かすか**: 外部実行器が決める。Start 呼び出し自体は CPU queue への投入とは限らず、その場で同期完了してもよい。
- **何を借りるか**: executor と物理資源の借用は全開始済み作業の静止まで維持する。plan は借りた executor や device を Dispose しない。実行先を捕捉した lambda の Target を調べて推測することもしない。

終了通知は特定の plan と stage に内部で結び付いた PipelineStageCompletionToken だけで行う。同じ stage ID は開始から終端まで変えない。default、重複、完了後の遅延通知は false とし、再度の依存伝播を起こさない。plan 自体を再利用しないため、古い通知が次の実行世代へ到達する経路はない。

Success は成功、True と False は成功時の選択出力を要求する。不成立の stage は Start を呼ばず省略し、省略も一度だけ終端として後続へ伝える。Always は成功・失敗・取消・省略のいずれでも成立する。条件を積和形へ展開せず、明示した辺と制御点のまま処理する。

### 共通のアプリ補助コード

以下は全例で使う最小のアプリ定義である。動作を切り替える処理は外部実行器側だけに置く。Pending に保管する token は手動で終わる外部処理の代用品であり、本番の GPU backend ではない。例は単一呼び出し元から通知するため、実際の並列 callback に対応するアプリでは辞書と共有値も同期する。

~~~csharp
using System;
using System.Collections.Generic;
using Lumyte.Pipelines;

sealed class AppState
{
    public int Value;
    public bool Choice = true;
    public bool Submitted;
    public readonly List<string> Log = new();
    public readonly Dictionary<string, PipelineStageCompletionToken> Pending = new();
}

sealed class AppExecutor : IPipelineStageExecutor<AppState>
{
    public void Start(LogicalStageKey key, int callSiteId, AppState state,
        PipelineStageCompletionToken completion)
    {
        state.Log.Add($"{callSiteId}:{key.Id}");
        switch (key.Id)
        {
            case "produce": state.Value = 10; break;
            case "increment": state.Value++; break;
            case "choose": completion.TryComplete(state.Choice); return;
            case "submit": state.Submitted = true; break;
            case "fence":
                if (state.Submitted)
                {
                    state.Pending.Add(key.Id, completion);
                    return;
                }
                break; // 投入していない場合、待つ外部作業はない。
            case "left":
            case "right":
            case "prepare":
            case "payload":
                state.Pending.Add(key.Id, completion); return;
        }
        completion.TryComplete();
    }
}
~~~

### 利用例1: 同期の直列処理

produce → increment は前掲の変更後のコードに対応する。Start(produce) の中で完了しても、次の開始を再帰的に積み重ねず、開始可能列を反復して進める。10 を書いた後で increment が読み、結果は 11 となる。

### 利用例2: 二つの未完了処理から合流する

left と right を独立に開始し、その両方から joined へ接続する。left が未完了でも right の Start を呼べることと、両方の終了まで joined を始めないことを区別する。物理的な同時実行は外部実行器の責務である。

~~~csharp
using var plan = new CompiledPipelinePlan(
    [
        new PipelineStageDefinition(new LogicalStageKey("left")),
        new PipelineStageDefinition(new LogicalStageKey("right")),
        new PipelineStageDefinition(new LogicalStageKey("joined"))
    ],
    [new PipelineDependency(0, 2), new PipelineDependency(1, 2)]);
var state = new AppState();
var completion = plan.ExecuteAsync(new AppExecutor(), state);
// ここで left と right は両方 Pending、joined は未開始。
state.Pending["left"].TryComplete();
state.Pending["right"].TryComplete();
await completion;
~~~

### 利用例3: 真偽の分岐、省略、再合流

choose → (true-path | false-path) → merge とする。非選択枝は外部通知を待たず省略され、選択枝の成功と非選択枝の省略が伝わった後、Any の merge が始まる。

~~~csharp
using var plan = new CompiledPipelinePlan(
    [
        new PipelineStageDefinition(new LogicalStageKey("choose")),
        new PipelineStageDefinition(new LogicalStageKey("true-path")),
        new PipelineStageDefinition(new LogicalStageKey("false-path")),
        new PipelineStageDefinition(new LogicalStageKey("merge"), PipelineJoin.Any)
    ],
    [new PipelineDependency(0, 1, PipelineCondition.True), new PipelineDependency(0, 2, PipelineCondition.False), new PipelineDependency(1, 3), new PipelineDependency(2, 3)]);
await plan.ExecuteAsync(new AppExecutor(), new AppState { Choice = false });
// choose、false-path、merge が開始され、true-path は省略される。
~~~

### 利用例4: 準備と入力を並行し、記録、投入、実完了待ちへ進む

(prepare & payload) → record → submit → fence → publish と構成する。prepare は公開 lifecycle API ではなく、一つの論理操作名である。fence は cleanup stage とし、submit の終端を Always で受ける。

~~~csharp
using var plan = new CompiledPipelinePlan(
    [
        new PipelineStageDefinition(new LogicalStageKey("prepare")),
        new PipelineStageDefinition(new LogicalStageKey("payload")),
        new PipelineStageDefinition(new LogicalStageKey("record")),
        new PipelineStageDefinition(new LogicalStageKey("submit")),
        new PipelineStageDefinition(new LogicalStageKey("fence"), cleanup: true),
        new PipelineStageDefinition(new LogicalStageKey("publish"))
    ],
    [new PipelineDependency(0, 2), new PipelineDependency(1, 2), new PipelineDependency(2, 3), new PipelineDependency(3, 4, PipelineCondition.Always), new PipelineDependency(4, 5)]);
var state = new AppState();
var completion = plan.ExecuteAsync(new AppExecutor(), state);
// prepare と payload の両方が未完了でも開始済み。
state.Pending["prepare"].TryComplete();
state.Pending["payload"].TryComplete();
// submit が戻っただけでは publish しない。
state.Pending["fence"].TryComplete(); // 実際には外部 fence callback が通知する。
await completion;
~~~

このコードでは prepare、payload と fence を手動で完了させ、record、submit、publish は即時完了する模擬操作とする。実際の GPU 実行では外部実行器が queue の投入と fence 登録を行い、実作業が終わったときだけ token を終える。Submitted は外部実行器が作業を受理した記録であり、実完了の記録ではない。submit の終了通知後、fence の開始前に取消や兄弟 stage の失敗が起きても、fence は抑止せず、受理済み外部作業の実完了まで全体を完了させない。submit 自体が省略された場合も Always で fence に進むが、Submitted が false なので待たずに完了する。publish は通常 stage のままなので、失敗・取消時には開始しない。これは cleanup と条件辺で明示するアプリの責務であり、engine が未宣言の外部作業を自動追跡する保証ではない。

native 資源の lease、GPU 配列、描画 API 全体の意味はこの判断に含めない。

### 利用例5: 失敗・取消後も開始済み処理を待ち、後始末する

(left & right) → cleanup の cleanup は両先行の終端を Always で待つ。左の失敗または取消だけで全体を完了せず、右の実完了後に後始末してから結果を返す。

~~~csharp
using var plan = new CompiledPipelinePlan(
    [
        new PipelineStageDefinition(new LogicalStageKey("left")),
        new PipelineStageDefinition(new LogicalStageKey("right")),
        new PipelineStageDefinition(new LogicalStageKey("cleanup"), cleanup: true)
    ],
    [new PipelineDependency(0, 2, PipelineCondition.Always), new PipelineDependency(1, 2, PipelineCondition.Always)]);
var state = new AppState();
var completion = plan.ExecuteAsync(new AppExecutor(), state);
bool cancelInstead = false; // true にすると stage 取消の例になる。
if (cancelInstead) state.Pending["left"].TryCancel();
else state.Pending["left"].TryFail(new InvalidOperationException("left failed"));
state.Pending["right"].TryComplete();
try { await completion; }
catch (InvalidOperationException) { /* cleanup の後で最初の失敗を観測する。 */ }
catch (OperationCanceledException) { /* 取消でも cleanup と静止の後。 */ }
~~~

cleanup フラグは「失敗・取消後でも開始を許す」指定であり、依存条件を無視する指定ではない。開始済み処理を中断したことにはせず、作業を表す Task wrapper だけ先に取消しても静止とはみなさない。資源を使用する全 stage の終端を明示的に cleanup の先行へ接続する。

### 利用例6: 専用 template を二回挿入し、実行ごとに新しい plan を作る

PipelineTemplate の直接構築 → Concat → CompiledPipelinePlan の直接構築 → ExecuteAsync とする。template は実行状態や可変 callback を持たず、同じ template の二回の結合は異なる呼び出し位置 ID に展開される。

~~~csharp
var template = new PipelineTemplate(
    [new PipelineStageDefinition(new LogicalStageKey("produce")),
     new PipelineStageDefinition(new LogicalStageKey("increment"))],
    [new PipelineDependency(0, 1)]);
// 次の template の添字は 2,3 に移り、crossDependencies は全体の添字を使う。
PipelineTemplate twice = template.Concat(template, [new PipelineDependency(1, 2)]);
for (int execution = 0; execution < 2; execution++)
{
    using var plan = new CompiledPipelinePlan(twice); // 毎回別の一回実行オブジェクト。
    var state = new AppState();
    await plan.ExecuteAsync(new AppExecutor(), state);
    // callSiteId は一つ目が 0,1、二つ目が 2,3。
}
~~~

### 利用例7: template の境界を越えて stage を接続する

ソースの単位は実行の障壁ではない。outer → inner[0] → inner[1] → after は一枚のグラフになり、template 全体を不透明な Execute 呼び出しとして包まない。Concat は後半の添字を前半の stage 数だけずらす。追加する境界越えの辺は、結合後の全体添字で指定する。

~~~csharp
var inner = new PipelineTemplate(
    [new PipelineStageDefinition(new LogicalStageKey("a")),
     new PipelineStageDefinition(new LogicalStageKey("b"))],
    [new PipelineDependency(0, 1)]);
var outer = new PipelineTemplate([new PipelineStageDefinition(new LogicalStageKey("outer"))], []);
var after = new PipelineTemplate([new PipelineStageDefinition(new LogicalStageKey("after"))], []);
PipelineTemplate combined = outer
    .Concat(inner, [new PipelineDependency(0, 1)])
    .Concat(after, [new PipelineDependency(2, 3)]);
// combined.Stages と combined.Dependencies から平坦な定義を観測できる。
using var plan = new CompiledPipelinePlan(combined);
await plan.ExecuteAsync(new AppExecutor(), new AppState());
~~~

### 利用例8: 入力配列の snapshot と一回限りの実行

入力配列 → constructor の snapshot → 元配列の変更 → ExecuteAsync の順でも、構築時の定義を維持する。一方、開始済み・完了済みの plan への再度の ExecuteAsync は、同時呼び出し、成功後、失敗後、取消後のすべてで拒否する。共有の実行結果を返す冪等入口ではない。

~~~csharp
PipelineStageDefinition[] declarations =
[
    new PipelineStageDefinition(new LogicalStageKey("left")),
    new PipelineStageDefinition(new LogicalStageKey("increment"))
];
PipelineDependency[] dependencies = [new PipelineDependency(0, 1)];
using var plan = new CompiledPipelinePlan(declarations, dependencies);
// constructor は入力を複製済み。元配列を変更しても plan の意味は変わらない。
declarations[0] = new PipelineStageDefinition(new LogicalStageKey("right"));
dependencies[0] = new PipelineDependency(1, 0);
var executor = new AppExecutor();
var state = new AppState();
var completion = plan.ExecuteAsync(executor, state);
try { await plan.ExecuteAsync(executor, state); }
catch (InvalidOperationException) { /* 実行中の再呼び出しを拒否。 */ }
state.Pending["left"].TryComplete(); // right ではなく、元の left が開始している。
await completion; // 元の依存 0 → 1 に従って increment が実行される。
try { await plan.ExecuteAsync(executor, state); }
catch (InvalidOperationException) { /* 終了後の再呼び出しも拒否。 */ }
~~~

### 終了、再入と失敗の契約

Start はグラフの lock の外で呼ぶ。同期の終了通知や別スレッドの終了通知が競合しても、一つの終端を一度だけ取り込み、反復処理で開始と省略を進める。全開始済み stage の終了通知と進行中の Start 呼び出しが静止し、終端の依存伝播を排出してから全体を完了する。

実行前または静止後の plan.Dispose は許し、実行中は InvalidOperationException とする。破棄済み plan の実行は ObjectDisposedException とし、Dispose は借用資源を解放しない。返された ValueTask は一度だけ await して結果を観測する。

最初の失敗を保持し、失敗を取消より優先する。失敗または取消では未開始の通常 stage を抑止し、依存が成立する cleanup stage は全開始済み stage の静止を待って進める。Start は速やかに戻る必要があり、終了通知後に投げた例外も全体の失敗として保持し、開始済みの兄弟 stage の静止を待つ。終了通知なしに Start が例外を投げた場合、その stage 自体は終了したものとして扱うため、executor は未完了の外部作業を残してはならない。既に外部作業を受理している場合は Start から例外を投げず、token を保持し、実作業の静止後に TryFail で失敗を通知する。通知されない開始済み作業を成功扱いする timeout や、外部資源の自動解放は設けない。executor は自身が受理した作業の静止後に必ず終了通知する責務を負う。

### 平坦な表現と容量

stage の ID は平坦な配列の添字とし、後続辺は連続区間で持つ。通常の直列経路に stage ごとの class、Task、closure や合流専用 counter を要求せず、複数の先行を持つ箇所だけに合流用状態を置く。条件の通知と省略の伝播は各 stage と辺について一度ずつ行い、明示グラフに対して O(V + E) の範囲で処理する。有限 DAG を対象にし、循環による反復は扱わない。

stage record は SuccessorBegin と ControlIndex の二つの int からなる8バイトの値である。ID 自体は配列の添字なので重複保存しない。後続辺の終端は次の stage の SuccessorBegin、最終 stage では辺配列の長さとする。

この表現は plan 全体が stage record の大きさだけで済むという意味ではない。辺、条件、共有の論理定義、開始可能列、stage の状態、実行中の context と完了管理を別に持つ。診断名から呼び出し位置への対応は論理メタデータであり、配送先表を plan に埋め込む理由にはしない。

## 検討した代替案

- **アプリの async 関数だけで順序を表す**: 小さい直列処理には適切である。分岐の省略、複数の開始済み処理の静止、失敗後の後始末まで共有したい場合は同じ制御を各アプリで書く必要がある。
- **既存 JobGraph と workflow を拡張する**: 実行先・予約・owner を統合できる一方、外部実行器だけを使う論理制御にも runtime への所属を要求する。この追加では配送責務を分離する。
- **コンパイル済み plan を再利用し、毎回別の Run を作る**: メタデータの再利用は容易だが、plan と Run の所有境界や通知世代を増やす。一回分の状態を plan 自身に持たせ、再利用は専用 template に限定する。
- **template 全体を一つの stage として実行する**: source の分割は容易だが、境界を越える依存と合流を隠してしまう。メタデータを平坦に展開し、呼び出し位置を新しく割り当てる。
- **可変な組立てオブジェクトから実行用オブジェクトを作る**: 編集途中の操作は書きやすいが、直接構築する定義とは別の可変状態と確定操作が増える。定義の配列と constructor による検証・複製で境界を一つにする。
- **制御グラフ自身を CPU scheduler にする**: 並列数や affinity を一箇所で扱えるが、制御と配置を再び結び付ける。外部 executor の選択に任せる。

## 結果と影響

利用者は同じ論理手順を外部実行器へ渡し、同期完了、非同期完了、真偽分岐、合流と後始末を同じ終了通知で扱える。一回実行の状態は plan に集約し、再利用する定義は template に分離するため、実行のたびに新しいコンパイル済みオブジェクトを作る負担が生じる。

既存 Execution API の受付と所有権契約は維持する。新機構は thread pool、物理 queue、host の完全な schema、GPU 配列や native backend を提供しない。外部実行器の終了通知、context 内の共有値の同期、資源の利用権と静止後の解放は利用側の責務となる。公開 Reflection や source generator を実行の前提にはしない。

受け入れ条件は、八つの利用例に加え、default・重複・遅延 token、入力配列の変更、辺の添字範囲、自己辺・循環・容量超過、深い同期直列経路、再入、同時終了通知、最初の失敗、事前取消と実行中取消を確認することである。メモリについては record の実サイズと合流状態の配置を構造テストで確認し、plan 全体の費用や速度の保証に読み替えない。手動の外部完了による検証は native device や実際の fence 連携の検証を代替しない。

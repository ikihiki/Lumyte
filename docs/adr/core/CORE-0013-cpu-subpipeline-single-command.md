# ADR-CORE-0013: Environmentと境界フックで同期子を一つのCommand内に実行する

- 状態: 採用
- 日付: 2026-12-03
- 基準コミット: `630ef5157a353644574d5199d295f2a275d18b23`
- 変更関係: 独立した追加
- 変更元: [CORE-0010](CORE-0010-cpu-pipeline-execution-builder.md)のExecutionへのstage配送とCPU処理の契約
- 変更対象: 子の配送モード、Nodeを保持するEnvironment、開始・終了フック
- 継続する判断: 型付き配線、一回実行、親の所有、有限容量、実Command完了と開始済み仕事のdrain

## 背景

利用者は子のNode構造を残したまま、一つのCPU Command内で実行することを指定したい。基準ソースのCpuNode.QueueとCpuWorkNode.Startは各処理を既存Executionへ配送するため、同じruntimeや一workerという指定だけでは一つのCommandを表せない。

この変更内の旧案は、子の処理Node自体を保持しつつ、親のdispatch Node配列へ専用CpuSingleCommandNodeを配置した。これは固定mainにあるAPIではない。採用案ではその専用Nodeを作らず、元のNode配列とscopeのEnvironment、Nodeではない境界フックへ責務を分離する。以下の内部コードは採用案の実装抜粋であり、CPU固有Environmentとrunnerは内部実装である。共通planのEnvironment型と境界呼出し契約は公開APIとする。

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

### 2. Nodeの形を保つ

同期の一入力処理は次の型付きNodeのまま保持する。delegateをGet/Setの別プログラムへ書き換えたり、複数のdelegateを合成した機械語を生成したりする判断ではない。

~~~csharp
namespace Lumyte.Pipelines.Execution;

internal sealed class CpuUnaryNode<T, TResult>(CpuSlot<T> source, CpuSlot<TResult> output, Func<T, TResult> operation) : CpuWorkNode<TResult>(output, false)
{
    private protected override TResult Invoke() => operation(source.Get());
}
~~~

定義からinstanceのNode配列を作るCpuDefinition.Createは、全論理Nodeを生成してそのまま返す。別template instanceには新しいNodeとslotを作る。同じinstanceの元Nodeをboundary設定時に別Nodeへ置換しないという意味であり、複数instanceで可変Nodeを共有する意味ではない。

~~~csharp
internal CpuNode[] Create(CpuInstanceMap slots)
{
    int[] map = Enumerable.Range(0, Factories.Length).ToArray();
    var nodes = new CpuNode[Factories.Length];
    for (int i = 0; i < nodes.Length; i++)
    {
        nodes[i] = Factories[i].Create(slots, map);
        nodes[i].Activation = Gates[i].Select(stage => slots.At(stage)).ToArray();
    }

    return nodes;
}
~~~

### 3. EnvironmentをNodeへ渡す

CpuNodeの共通入口は次の形とする。Environmentはこの一回実行のNodeへ渡すscope情報であり、process全体の可変なCurrentではない。

~~~csharp
internal void Execute(CpuExecutionEnvironment environment, PipelineStageCompletionToken completion)
{
    Environment = environment;
    environment.Dispatch(this, completion);
}
~~~

CpuExecutionEnvironmentは不変なContext/Parent/WorkContextの組を持つ。通常Environmentでは既存Queueへ、実Commandから派生したEnvironmentでは実アクセス権を確認してRunInlineへ進む。ThreadStaticやAsyncLocalで配送先を選ばない。WorkContextは実Command handlerから受け取り、利用者に任意のportやownerを注入させない。

~~~csharp
using Lumyte.Execution;

namespace Lumyte.Pipelines.Execution;

// Trusted immutable routing policy. A child never overwrites its parent's policy.
internal sealed class CpuExecutionEnvironment(CpuExecutionContext context, CpuExecutionEnvironment? parent = null, WorkContext? workContext = null, int? scopeId = null)
{
    internal CpuExecutionContext Context { get; } = context;

    internal CpuExecutionEnvironment? Parent { get; } = parent;

    internal WorkContext? WorkContext { get; } = workContext;

    internal int? ScopeId { get; } = scopeId;

    internal void Dispatch(CpuNode node, PipelineStageCompletionToken completion)
    {
        if (WorkContext is WorkContext commandContext)
        {
            commandContext.VerifyAccess();
            node.RunInline(Context, completion);
        }
        else
        {
            node.Queue(Context, completion);
        }
    }
}
~~~

同期CpuWorkNodeのinline経路では、元のInvokeを呼び結果をPublishする。非同期を同期waitへ変換しない。Branch/Mergeや入口・出口relayも元のNode処理を使う。

~~~csharp
private protected override void StartInline()
{
    if (asynchronous)
    {
        throw new InvalidOperationException("An asynchronous operation cannot run inline.");
    }

    Publish(Invoke());
}
~~~

### 4. コンパイル後はNode配列と境界表を別に持つ

小さい利用例の対応をC#の表で書くと次の形になる。これはindex対応の説明であり、公開APIがこれらの内部配列を返すという意味ではない。

~~~csharp
// 全論理Nodeを保持する。各要素は元のCpuNodeへの参照。
// logicalNodes[0] = 親Input
// logicalNodes[1] = 子Entry relay
// logicalNodes[2] = A
// logicalNodes[3] = B
// logicalNodes[4] = 子Exit relay
// logicalNodes[5] = 親after
int[] dispatchToLogical = [0, 1, 5];
// dispatch 1の境界表には、NodeではないCpuBoundaryRunnerを置く。
// private bodyの参照はlogicalNodes[1], [2], [3], [4]のまま。
// logicalNodes[1]をrunnerや別のCpuNodeに交換しない。
~~~

CpuDispatchDefinitionは論理indexからdispatch代表への対応と制御metadataを作る。SingleCommandの最外groupを一つのdispatch単位へまとめるため、外部依存edgeのindexは対応付ける。group出口からのSuccessを物理代表のTrue条件へ変換し、出力Unavailable時の真のskipを保つ。Always通知は失わない。Nodeを変更しないことと、依存metadataを全くloweringしないことは別である。

境界表の作成は次のとおりで、戻り値はCpuNode配列ではない。private planにも元Nodeへの参照を渡す。

~~~csharp
internal CpuBoundaryRunner?[] CreateBoundaries(CpuNode[] logical, CpuInstanceMap slots, IReadOnlyList<CpuSubPipelineInfo> groups)
{
    var boundaries = new CpuBoundaryRunner?[_logical.Length];
    for (int i = 0; i < boundaries.Length; i++)
    {
        int stage = _logical[i];
        if (_collapsed.TryGetValue(stage, out CpuSubPipelineInfo? group))
        {
            int[] members = group.Stages.ToArray();
            var map = new Dictionary<int, int>(members.Length);
            for (int index = 0; index < members.Length; index++)
            {
                map.Add(members[index], index);
            }

            PipelineDependency[] edges = _logicalMetadata.Dependencies.ToArray().Where(edge => map.ContainsKey(edge.Before) && map.ContainsKey(edge.After))
                .Select(edge => new PipelineDependency(map[edge.Before], map[edge.After], edge.Condition)).ToArray();
            var plan = new CompiledPipelinePlan<CpuExecutionEnvironment>(new PipelineTemplate(members.Select(member => _logicalMetadata.Stages[member]).ToArray(), edges, _budget), budget: _budget);
            boundaries[i] = new CpuBoundaryRunner(plan, members.Select(member => logical[member]).ToArray(), members, slots.At(group.ExitStage), groups.Where(scope => group.Stages.Contains(scope.EntryStage)).ToArray());
        }
    }

    return boundaries;
}
~~~

型付き共通planはコンパイル済み境界indexを保持し、境界ならEnterBoundary、それ以外ならStartを呼ぶ。CPU executorのStartが境界表を判定する方式にはしない。CPUのEnterBoundaryは具体的な開始フックへ接続し、Startは元の論理Nodeを取り出す。境界がない通常処理もEnvironmentを経由する。StageCountとEntry/Exit/Stagesは論理index、DispatchStageCountは親実行planのstage数でありCommand投入数ではない。

~~~csharp
private sealed class StageExecutor(CpuNode[] nodes, CpuDispatchDefinition dispatch, CpuBoundaryRunner?[] boundaries, CpuExecutionEnvironment[] scopes, IReadOnlyList<CpuSubPipelineInfo> groups) : IPipelineEnvironmentExecutor<CpuExecutionEnvironment>
{
    public void EnterBoundary(LogicalStageKey key, int callSiteId, CpuExecutionEnvironment environment, PipelineStageCompletionToken completion)
    {
        CpuBoundaryRunner boundary = boundaries[callSiteId] ?? throw new InvalidOperationException("Missing compiled CPU boundary.");
        boundary.Begin(dispatch.BoundaryParent(callSiteId) is int parent ? scopes[parent] : environment, completion);
    }

    public void Start(LogicalStageKey key, int callSiteId, CpuExecutionEnvironment environment, PipelineStageCompletionToken completion)
    {
        int logical = dispatch.LogicalStage(callSiteId);
        CpuExecutionEnvironment selected = environment;
        foreach (CpuSubPipelineInfo group in groups)
        {
            if (group.Stages.Contains(logical))
            {
                selected = scopes[group.Id];
            }
        }

        nodes[logical].Execute(selected, completion);
    }
}
~~~

### 4.1 共通planがEnvironment型と境界を認識する

`CompiledPipelinePlan<TEnvironment>`を追加する。Environment型はExecute時だけの任意context型ではなく、planの型引数で固定する。constructorに渡す`boundaryStages`はdispatch indexであり、範囲外・重複を拒否してsnapshotする。境界は普通のstage開始とは別の`IPipelineEnvironmentExecutor<TEnvironment>.EnterBoundary`へ配送する。旧非generic planは互換維持し、その依存engineを共有する。新しいschedulerやEnvironmentのobject castは作らない。

~~~csharp
// CPU program生成時。境界indexはコンパイル済みdispatch対応から求める。
var plan = new CompiledPipelinePlan<CpuExecutionEnvironment>(
    definition.DispatchMetadata,
    definition.Dispatch.BoundaryStages,
    definition.Budget);

// 実行時。plan自身が受け取るEnvironmentの型も値も明示する。
ValueTask work = plan.ExecuteAsync(executor, rootEnvironment, cancellationToken);
~~~

型付きplan内部の分岐は次の実コードになる。依存engineから届いたindexを共通側で判定し、境界入口にも同じ型のEnvironmentを渡す。

~~~csharp
private sealed class Executor(IPipelineEnvironmentExecutor<TEnvironment> target, bool[] boundaries) : IPipelineStageExecutor<TEnvironment>
{
    public void Start(LogicalStageKey key, int callSiteId, TEnvironment environment, PipelineStageCompletionToken completion)
    {
        if (boundaries[callSiteId])
        {
            target.EnterBoundary(key, callSiteId, environment, completion);
        }
        else
        {
            target.Start(key, callSiteId, environment, completion);
        }
    }
}
~~~

`EnterBoundary`は受け取った親Environmentを使って開始フックへ接続する。CPUの実Command handlerに入った後、派生Environmentを子の型付きplanへ渡す。したがって子planも`CompiledPipelinePlan<CpuExecutionEnvironment>`であり、executorが外からEnvironmentをcaptureするだけの構造ではない。

~~~csharp
// CpuBoundaryRunner.Invoke内。子planの全StartはこのEnvironmentを受け取る。
ValueTask work = plan.ExecuteAsync(
    new InlineExecutor(members, logicalIds, groups, environments),
    commandEnvironment);
~~~

Environmentは借用品で、planがDisposeする対象ではない。既に開始した境界はcompletionが通知されるまでactiveとして保持し、取消時もdrainする。CPU側のEndは従来どおり実Command sourceを観測してから通知する。子planへ入れ子のdispatch境界は再登録しない。同じCommand内のscope切替はEnvironment選択で行い、nested SingleCommandが別Commandを作らないようにする。

### 4.2 Environment切替は命令ではなく、境界表と引数選択として残る

コンパイル結果に`SetEnvironment`／`PushEnvironment`／`PopEnvironment`という命令や専用Nodeは追加しない。「上書き」は共有変数への代入ではなく、実行対象Nodeへ渡すEnvironment引数の選択である。Environment自体は実行instanceごとに作り、Command用Environmentは実際のhandlerへ入ってから作る。コンパイル時にWorkContextを保存して使い回すことはない。

前節の6 Node例を、コンパイル後に保持する構造と実行時処理へ分けると次のようになる。配列の内容は説明用だが、型と役割は実装に対応する。

~~~csharp
// コンパイル済み構造（内容を図示したもの）
// logicalNodes: [Input, Entry, A, B, Exit, after]  元のNode参照
// dispatchToLogical: [0, 1, 5]
// boundaries: [null, runner, null]
// runnerのprivate plan: local 0..3 → logical 1..4
// runnerのmembers: [Entry, A, B, Exit]            同じNode参照
// runnerのgroups: Id / ParentId / EntryStage / ExitStage / Stages
// 親plan: dispatch 0 → 1 → 2
// 子の出力Success依存は、dispatch 1のAvailable=Trueに対応する。
~~~

つまりdispatch 1は「Environmentを書き換える命令」ではない。`boundaries[1]`が存在するため、型付きplanはEnterBoundaryを呼び、CPU executorはEntry Nodeを直接動かす代わりに`runner.Begin(parentEnvironment, completion)`を呼ぶ。実Commandのhandlerが始まると、下記の実装でcommand専用Environmentとscope別Environment表を作る。

~~~csharp
var commandEnvironment = new CpuExecutionEnvironment(Context, _environment, workContext);
var environments = new Dictionary<int, CpuExecutionEnvironment>(groups.Count);
foreach (CpuSubPipelineInfo group in groups)
{
    environments.Add(group.Id, new CpuExecutionEnvironment(
        Context,
        group.ParentId is int parent && environments.TryGetValue(parent, out CpuExecutionEnvironment? ancestor) ? ancestor : commandEnvironment,
        workContext,
        group.Id));
}
~~~

private planが内部Nodeを開始するときの実コードは次のとおり。`ids[callSiteId]`で元の論理indexへ戻し、そのNodeを含むscopeのEnvironmentを選ぶ。scopeは親から子の順で保持されるため、入れ子では内側のscopeが選ばれる。ここで変更する`environment`はこのStart呼出しのローカル変数であり、親Environmentや兄弟の実行状態ではない。

~~~csharp
CpuExecutionEnvironment environment = commandEnvironment;
foreach (CpuSubPipelineInfo scope in scopes)
{
    if (scope.Stages.Contains(ids[callSiteId]))
    {
        environment = environments[scope.Id];
    }
}

nodes[callSiteId].Execute(environment, completion);
~~~

`Execute`からEnvironmentの`Dispatch`へ進み、WorkContextを持つ場合は`RunInline`、通常は`Queue`を選ぶ。このためNode配列は変わらず、配送方針だけが異なる。入れ子でも既に保持している同じCommandのWorkContextを引き継ぎ、別Commandを投入しない。

出口にも`PopEnvironment`命令はない。子のprivate plan終了後、実Commandのsourceを`End`で一回観測し、親planへavailability／fault／cancelを通知する。親の後続Nodeは、親executorが保持しているEnvironmentを再び引数として受け取る。親の値を変更していないので、復元代入やstackのpopは不要である。取消・例外でも共有Environmentが切替途中のまま残ることはない。ただし開始済みCommandのdrainとsource観測までの保持は必要であり、Environmentを捨てるだけで終了扱いにはしない。

### 5. 子の開始フックから一つのCommandへ入る

CpuBoundaryRunnerはCpuNodeを継承しない。閉じた子の依存plan、元Nodeへの参照、元の論理index、出口slotとscope metadataを保持し、固定登録したCommandPortを所有する。下記は同クラス内の実装抜粋で、Contextは開始時の親Environment.Context、_completionは外側の物理planの完了tokenである。

Beginは親Environmentを保存し、既存rootのworkflow contextへ開始を配送する。この時点で子Nodeを親のcontextで先に実行しない。

~~~csharp
internal void Begin(CpuExecutionEnvironment environment, PipelineStageCompletionToken completion)
{
    if (Interlocked.Exchange(ref _begun, 1) != 0)
    {
        throw new InvalidOperationException("A CPU boundary can begin only once.");
    }

    _environment = environment;
    _completion = completion;
    try
    {
        Context.Scheduler.Post(static state => ((CpuBoundaryRunner)state!).StartSafely(), this);
    }
    catch (Exception error)
    {
        Context.AbortPending();
        completion.TryFail(error);
    }
}
~~~

Startで実際に一つのCommandを投入する。入力受付拒否・取消・容量不足を成功へ変えない。Endpoint.Portは同じrunnerの固定CommandPortであり、instanceは正規の登録endpointを借用する。

~~~csharp
private void StartSafely()
{
    try
    {
        Start();
    }
    catch (Exception error)
    {
        Context.AbortPending();
        _completion.TryFail(error);
    }
}
~~~

~~~csharp
private void Start()
{
    var command = new Command(this, _endpoint);
    CommandEnqueueStatus status = _endpoint.Port.Enqueue(in command, out _source, Context.CancellationToken);
    if (status == CommandEnqueueStatus.Accepted)
    {
        if (_source!.GetStatus(0) == ValueTaskSourceStatus.Pending)
        {
            _source.OnCompleted(static state => ((CpuBoundaryRunner)state!).Notify(), this, 0, ValueTaskSourceOnCompletedFlags.None);
        }
        else
        {
            Notify();
        }
    }
    else if (status == CommandEnqueueStatus.Canceled)
    {
        _completion.TryCancel();
    }
    else
    {
        Context.AbortPending();
        _completion.TryFail(status == CommandEnqueueStatus.QueueFull
            ? new ExecutionQueueFullException("CPU stage capacity is exhausted.")
            : new InvalidOperationException("CPU stage admission is closed."));
    }
}
~~~

Command handlerは実WorkContextとendpoint所有を確認してInvokeする。内部のCpuCommandContextはテスト用の実handler識別で、Environment配送の選択には使わない。WorkContextにCommand識別子や取消tokenの公開getterがあるとみなさない。

~~~csharp
private sealed class Handler(Endpoint owner) : ICommandHandler<Command, CpuInlineOutcome>
{
    public CpuInlineOutcome Execute(in Command command, in WorkContext context)
    {
        context.VerifyAccess();
        if (!ReferenceEquals(command.Owner, owner) || !ReferenceEquals(command.Runner._endpoint, owner))
        {
            throw new InvalidOperationException("Foreign CPU boundary endpoint.");
        }

        object? previous = CpuCommandContext.Identity;
        WorkContext? previousContext = CpuCommandContext.WorkContext;
        CpuCommandContext.Set(command.Runner, context);
        try
        {
            return command.Runner.Invoke(in context);
        }
        finally
        {
            CpuCommandContext.Set(previous, previousContext);
        }
    }
}
~~~

### 6. 子Environmentを派生し、元Nodeを同じCommand内で進める

Invokeは親Environmentを書き換えず、command Environmentと入れ子のscope Environmentを新しく作る。内側の宣言modeがPerStageでも、SingleCommand祖先の実Command leaseを引き継いでinline実行する。各instanceがそれぞれの環境と状態を持つ。

共通の`CompiledPipelinePlan<CpuExecutionEnvironment>`が型付きEnvironmentを受け取り、既存の非generic依存engineへ依存の準備と全終端の判定を委譲する。private planへ外部tokenの取消callbackを登録しないため、取消通知スレッドがdrainを奪ってCommand外でNodeを実行することはない。返ったValueTaskが未完了なら不変条件違反で、pendingな仕事を待つブロック処理は入れない。

~~~csharp
private CpuInlineOutcome Invoke(in WorkContext workContext)
{
    var commandEnvironment = new CpuExecutionEnvironment(Context, _environment, workContext);
    var environments = new Dictionary<int, CpuExecutionEnvironment>(groups.Count);
    foreach (CpuSubPipelineInfo group in groups)
    {
        environments.Add(group.Id, new CpuExecutionEnvironment(
            Context,
            group.ParentId is int parent && environments.TryGetValue(parent, out CpuExecutionEnvironment? ancestor) ? ancestor : commandEnvironment,
            workContext,
            group.Id));
    }

    // No external cancellation callback: only this real handler may drain the body.
    ValueTask work = plan.ExecuteAsync(new InlineExecutor(members, logicalIds, groups, environments), commandEnvironment);
    if (!work.IsCompleted)
    {
        throw new InvalidOperationException("A synchronous child plan did not finish inline.");
    }

    if (work.IsCanceled)
    {
        try
        {
            work.GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            return CpuInlineOutcome.Canceled;
        }
    }

    work.GetAwaiter().GetResult();
    return export.HasValue ? CpuInlineOutcome.Available : CpuInlineOutcome.Unavailable;
}
~~~

private planのexecutorは、その論理memberのscope Environmentを選び、同じNode.Executeを呼ぶ。親障害や利用者token取消のcheckpointは同期callbackの間に置く。

~~~csharp
private sealed class InlineExecutor(CpuNode[] nodes, int[] ids, IReadOnlyList<CpuSubPipelineInfo> scopes, Dictionary<int, CpuExecutionEnvironment> environments) : IPipelineEnvironmentExecutor<CpuExecutionEnvironment>
{
    public void EnterBoundary(LogicalStageKey key, int callSiteId, CpuExecutionEnvironment environment, PipelineStageCompletionToken completion) => throw new InvalidOperationException("Nested scopes inherit the active command; no additional dispatch boundary is allowed.");

    public void Start(LogicalStageKey key, int callSiteId, CpuExecutionEnvironment commandEnvironment, PipelineStageCompletionToken completion)
    {
        if (commandEnvironment.Context.IsStopping)
        {
            completion.TryCancel();
            return;
        }

        CpuExecutionEnvironment environment = commandEnvironment;
        foreach (CpuSubPipelineInfo scope in scopes)
        {
            if (scope.Stages.Contains(ids[callSiteId]))
            {
                environment = environments[scope.Id];
            }
        }

        nodes[callSiteId].Execute(environment, completion);
    }
}
~~~

### 7. 終了フックで実Command結果を観測する

private bodyの論理出口が完了しただけでは、親の出口を成功にしない。Commandの通知を親のworkflow contextへ戻してからEndを呼び、実IValueTaskSourceを一度だけ観測する。通知の配送自体が失敗した場合も、受理済みsourceを観測してから失敗を返す。

~~~csharp
private void Notify()
{
    try
    {
        Context.Scheduler.Post(static state => ((CpuBoundaryRunner)state!).End(null), this);
    }
    catch (Exception error)
    {
        End(error);
    }
}
~~~

~~~csharp
private void End(Exception? routingError)
{
    IValueTaskSource<CpuInlineOutcome> source = _source!;
    ValueTaskSourceStatus status = source.GetStatus(0);
    if (status == ValueTaskSourceStatus.Pending || Interlocked.CompareExchange(ref _observed, 1, 0) != 0)
    {
        return;
    }

    try
    {
        CpuInlineOutcome value = ObserveSource(source);
        if (routingError is not null)
        {
            Context.AbortPending();
            _completion.TryFail(routingError);
        }
        else if (value == CpuInlineOutcome.Canceled)
        {
            _completion.TryCancel();
        }
        else
        {
            _completion.TryComplete(value == CpuInlineOutcome.Available);
        }
    }
    catch (Exception error)
    {
        if (status == ValueTaskSourceStatus.Canceled)
        {
            _completion.TryCancel();
        }
        else
        {
            Context.AbortPending();
            _completion.TryFail(error);
        }
    }
    finally
    {
        _source = null;
    }
}
~~~

Available/Unavailable/Canceledは処理結果の内部区分であり、userの出力値をboolへ変えるものではない。Unavailableでは外側tokenのFalse portとTrue条件の依存によって後続をskipさせる。Command sourceがFaultedならOperationCanceledExceptionも元の障害として扱い、実statusがCanceledの場合と区別する。

### 8. モード、失敗、所有の契約

- **同期限定**: SingleCommandの宣言全体でStageAsyncを拒否する。入力数1〜10、完了済みValueTask、未選択branch、templateのInvoke、nested scopeを含む。外部待ちが必要ならPerStageとする。同期delegate内で兄弟や外部の完了をブロックして待たない。
- **全終端**: 選択出力だけでなく未使用の同期副作用、identity、内部skipと入れ子も終端になるまで子を完了にしない。元のNodeが持つ型付きslotとdelegateを保持し、親の無関係な兄弟は親Environmentで進む。
- **非干渉**: 子に入っても共有親Environmentを上書きしない。終了時にglobal値を復元する方式ではなく、親参照と子の実Command leaseを持つscope値を渡す。例外・取消・skip後も他のbranch/instanceの配送先を変えない。同じ可変Nodeを並行または再入実行しない。
- **取消と障害**: 元の利用者tokenのidentityを維持し、親の障害は内部停止flagで未開始のinline callbackを抑止する。開始済み同期delegateは強制中断しない。障害優先・元例外の分類を維持する。
- **runtime停止**: Stop/CancelPendingは、既に開始したCommandのbodyをdrainする既存規則のままである。別途の利用者token取消や親障害がなければ、内部stageを途中で打ち切るruntime shutdown tokenを新設しない。
- **容量と構築**: 論理node/edge/controlのPipelineBudgetと深さ64の上限を維持する。Environment/境界表/private planの保持量も有限な定義から確保する。不正enum、非同期member、所属違い、名前や容量不足で親を部分変更しない。
- **寿命と再利用**: 元Node/slot/private plan/Environment/完了sourceは親instanceの所有下で、終了と実source観測を待ってclearする。templateの固定endpointを借用しても別instanceの入力・scope・完了状態は共有しない。入力とcaptureを自動Disposeしない。
- **スレッドと入力**: SingleCommand bodyはそのhandlerと同じ物理スレッドで動くが、任意ホストへの配置指定ではない。program/template/subpipelineの入口は一つの型付きaggregateのままで、Stageの直接入力数1〜10と混同しない。新runtime/scheduler/workerや再帰的な子root ExecuteAsyncを作らない。

### 公開API差分

共通Pipelinesに次を追加する。既存の非generic `CompiledPipelinePlan`と`IPipelineStageExecutor<TContext>`は維持する。

~~~csharp
public sealed class CompiledPipelinePlan<TEnvironment> : IDisposable
{
    public CompiledPipelinePlan(PipelineTemplate template,
        ReadOnlySpan<int> boundaryStages = default, PipelineBudget? budget = null);
    public int StageCount { get; }
    public ValueTask ExecuteAsync(IPipelineEnvironmentExecutor<TEnvironment> executor,
        TEnvironment environment, CancellationToken cancellationToken = default);
    public void Dispose();
}

public interface IPipelineEnvironmentExecutor<TEnvironment>
    : IPipelineStageExecutor<TEnvironment>
{
    void EnterBoundary(LogicalStageKey key, int callSiteId,
        TEnvironment environment, PipelineStageCompletionToken completion);
}
~~~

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

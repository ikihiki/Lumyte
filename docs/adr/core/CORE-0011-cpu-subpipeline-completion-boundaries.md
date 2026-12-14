# ADR-CORE-0011: CPUサブパイプラインの終端境界とEnvironmentを定義する

- 状態: 採用
- 日付: 2026-12-03
- 基準コミット: `630ef5157a353644574d5199d295f2a275d18b23`
- 変更関係: 独立した追加
- 変更元: [CORE-0010](CORE-0010-cpu-pipeline-execution-builder.md)の型付きCPU構築とtemplateの契約
- 変更対象: 子の構築scope、親への出力境界、構造metadata、型付きEnvironment planと境界フック
- 継続する判断: 固定Execution登録、typed配線、templateの再利用、一回実行、親runtimeの所有と取消

## 背景

複数のCPU処理を一つのまとまりとして扱う利用者は、選んだ結果だけでなく、そのまとまりに含めた副作用や非同期処理の終了も待ってから後続処理へ進みたい。基準コードのCpuGraph.Invokeはtemplateの選択出力を親へ接続するため、無関係な内部処理が残っていても、その出力を使う後続stageは開始できる。

基準ソースはsrc/Core/Lumyte.Pipelines.ExecutionのCpuGraph.cs、CpuPipelineBuilder.cs、CpuPipelineTemplateBuilder.cs、CompiledCpuPipeline.csと、src/Core/Lumyte.PipelinesのPipelineCondition.cs・CompiledPipelinePlan.csである。ルート全体の完了が開始済み処理をdrainする契約と、途中の親stageが子全体を待つ契約は異なる。

## 決定

CPU builderへSubPipelineを加え、子の専用scopeで構築した複数stageを、全内部処理の終端を待つ一つの出力境界として親へ接続する。再利用の定義であるtemplateとは区別し、同じ親Execution runtimeの依存グラフ上で実行する。子専用runtime・schedulerや、利用者向けの子単体ExecuteAsyncは作らない。

### 利用者の変更前・変更後

以下は構築部分の抜粋である。moduleはCpuPipelineModule、inputはint、releaseは呼び出し側が完了させる`TaskCompletionSource<int>`とする。runtimeの固定owner準備・開始・pump・停止とprogramの一回実行結果の観測は、CORE-0010と同じ手順で行う。

変更前の実APIでは、二つのstageを並べても、それらをまとめて待つ子の境界にはならない。

~~~csharp
using var builder = module.CreateBuilder<int>("before");
var selected = builder.Stage("double", builder.Input, static value => value * 2);
_ = builder.StageAsync<int, int>("side-effect", builder.Input,
    async (value, token) =>
    {
        int addition = await release.Task;
        token.ThrowIfCancellationRequested();
        return value + addition;
    });
var next = builder.Stage("after", selected, static value => value + 1);
using var program = builder.Build(next);
// afterはdoubleだけに依存し、side-effectが待機中でも開始できる。
~~~

変更後はSubPipelineの返り値が、子全体を待つ親側の値となる。構築callbackはその場で一回だけ実行されるが、stageに渡した処理delegateは実行しない。

~~~csharp
using var builder = module.CreateBuilder<int>("after");
var prepared = builder.SubPipeline("prepare", builder.Input, child =>
{
    var selected = child.Stage("double", child.Input, static value => value * 2);
    _ = child.StageAsync<int, int>("side-effect", child.Input,
        async (value, token) =>
        {
            int addition = await release.Task;
            token.ThrowIfCancellationRequested();
            return value + addition;
        });
    return selected;
});
var next = builder.Stage("after", prepared, static value => value + 1);
using var program = builder.Build(next);
// afterはdoubleとside-effectの終端後にだけ開始できる。
~~~

usingはSystem、System.Threading、System.Threading.Tasks、Lumyte.Pipelines.Executionとする。managed入力やcaptureは借用であり、subpipelineがそれらを自動Disposeする契約にはしない。

### 構築・配線とtemplate

SubPipelineは親の入力を子のInputへ接続し、子が返した一つの値を、子全体の終端を待つ新しい親の値として公開する。

- **scope**: 子は独立のsymbol ownerを持つ。親の値・別の子の値・default値を子内部で直接使わず、明示inputを介す。child callbackの返り値はその子に属するものだけを認め、callback終了後のchildへの追記や、子の中からの親builderへの再入変更を拒否する。
- **構築の失敗**: callback例外、foreign/defaultの出力、名前衝突、容量不足では親へ部分的な子を残さない。追加分のmetadata・名前・edge・groupを戻せない異常では構築を封印し、誤ったprogramをBuildさせない。
- **templateとの違い**: Invokeは再利用定義を展開する操作、SubPipelineは実行構造と終端境界を加える操作である。子の中のInvoke、子の入れ子、template builder内のSubPipelineも同じ配線・境界契約を使う。template化や再展開で境界を消さない。
- **独立性**: 二回の呼び出しは別の子となり、一つの返り値の再利用だけがproducer共有を表す。slot、node、終了source、取消、groupの識別を別instanceへ持ち越さない。scopeのsnapshotはprivateに保持し、閉じたpublic facadeを実行時に読み直さない。任意のdelegate captureをdeep cloneする保証ではない。

### 終端境界と親の実行

子の出力が早く計算されても、子に含めた全stageが終端になるまで親への出力を解放しない。

- **待つ範囲**: 選択出力に到達しないstage、非同期の副作用、内部branchの非選択skip、入れ子の子とtemplate呼び出しを含む。Inputをそのまま返すidentityの子にも同じ境界を置く。親の無関係な兄弟stageを子の一部として待たない。
- **依存**: 子の入口と出口を別call siteとし、出力のSuccessに加えて全内部終端のAlways通知を出口の条件へ接続する。非選択skipを待ち合わせの未完了として残さず、逆にskipやdefaultを成功した出力に変えない。Any合流の準備と、子全体の実行許可を分ける。
- **障害と取消**: 出口は通常stageであり、cleanup扱いで失敗後に値を公開しない。親の取消・最初の失敗は未開始の通常仕事を抑止し、開始済みasyncは実際の終端までdrainする。子だけが別の取消sourceで親の結果を先に完了させない。
- **配送と寿命**: 既定PerStageでは内部stageを既存ExecutionのCPU command/workflowへ配送し、独立した内部branchの並行開始を保つ。SingleCommandを選んだ同期子は別Commandを挟まずに依存順で実行し、非同期の待ちを同期waitへ変換しない。最終結果の観測・program Dispose・template binding容量の返却は既存ルート所有者の契約を継続する。

### コンパイル後の境界表現

通常のCPU builderのBuildが返す実行物は親の`CompiledCpuPipeline<TInput,TOutput>`一つであり、公開APIとして子ごとの独立したコンパイル済み実行物は返さない。SingleCommandの内部planも親instanceが所有し、子単体の実行や寿命管理を公開しない。子のnodeと依存edgeを親の論理定義へ展開し、入口・出口とgroup metadataで境界を残す。既定のPerStageではその論理定義を親の一つの`CompiledPipelinePlan<CpuExecutionEnvironment>`として実行する。SingleCommand指定の子では、論理構造を保持したまま実行用dispatch定義だけを一括化する。平坦化は実行用call siteの配置であって、子の構造や終端条件を消す最適化ではない。template builderのBuild結果にも同じ境界metadataを保存し、Invoke時に親のcall siteへ対応付けるが、template自体を子の実行状態にはしない。

~~~text
親のCompiledCpuPipeline
 ├ 子のEntryStage：親入力の受け取り・実行許可
 ├ 子の内部stage：A、B、非同期C、入れ子の子など
 ├ 子のExitStage：選択出力と全内部終端を待つ出力relay
 └ 親の後続stage：ExitStageの出力に依存

親.SubPipelines
 └ CpuSubPipelineInfo：Id / ParentId / EntryStage / ExitStage / Stages
~~~

- **実行上の境界**: SubPipelineの返り値は、選択した内部producerそのものではなく、出口relayに対応する親の`CpuValue<T>`である。入口と出口は通常の依存グラフ内のnodeであり、出口の成功条件は前節の全内部終端の契約に従う。
- **構造の表現**: `SubPipelines`の各項目は別の実行graphではなく、親の論理定義へ展開されたstage indexとgroupの親子関係を記述する。これらを、縮約したdispatch配列のindexとはみなさない。入れ子の親groupのStagesは内側のstageも含むため、互いに排他的な区間一覧ではない。metadataだけを取り出して実行を開始・完了させる操作は持たない。
- **所有の表現**: 子単体のExecuteAsync・Disposeや独立した完了sourceは公開しない。実行node、slot、取消と終端状態は親の一回実行状態に属し、子の完了後も親の既存の結果観測・Dispose契約に従う。

#### コンパイル後に残る境界のマーク

境界のマークはコンパイル後にも残す。ただし各nodeへBegin/Endの専用種別を付ける方式ではなく、親の`SubPipelines`に保持する`CpuSubPipelineInfo`が入口・出口のstage indexを指す方式とする。`Id`と`ParentId`が子の識別と階層を、`Stages`が所属を記録する。

- **node側**: `PipelineStageDefinition`にサブパイプライン専用の種別flagは追加しない。入口・出口は論理定義の通常のrelay nodeであり、実行順と終端待ちは依存edgeで成立する。SingleCommandのdispatch上の実行単位をまとめても、これらの論理境界をmetadataから消さない。元のNode配列を専用Nodeへ置き換えず、別の境界表とEnvironmentで配送を切り替える。名前の文字列や末尾のexit表記を解析して境界を判定しない。
- **metadata側**: 下記のEntryStage/ExitStageが、同じ親の論理graph内の入口・出口を示す。依存辺だけの配列ではどのgroupの境界かを表せないため、構造を扱う側はSubPipelinesも併せて参照する。CPU固有のgroup構造はCPU統合のコンパイル結果が保持する。一方、共通の型付きplanには境界dispatch indexを渡し、Environmentを受け取るEnterBoundary呼出しを認識させる。論理group metadataと共通planのdispatch境界を同一のindex空間とみなさない。

~~~csharp
// programは構築済みのCompiledCpuPipeline。stage indexはこの定義内でのみ有効。
foreach (CpuSubPipelineInfo boundary in program.SubPipelines)
{
    int begin = boundary.EntryStage;
    int end = boundary.ExitStage;
    IReadOnlyList<int> members = boundary.Stages;
    Console.WriteLine($"group={boundary.Id}, begin={begin}, end={end}, members={string.Join(",", members)}");
}
~~~

このマークは構造を識別する情報であり、実行中の状態や完了通知そのものではない。templateとInvokeでも既定の再対応付け契約に従って保持する。

#### 具体的なC#コード

次はImplicitUsingsを有効にしたnet10.0 consoleで、このADRの追加APIを使う構築・metadata確認コードである。参照assemblyはLumyte.Pipelines.Executionで、下位のLumyte.Pipelinesも参照する。runtimeは開始せず、stageの処理delegateも実行しない。

前半は実際のBuild結果から境界を読み、後半はこの具体例で生成する依存metadataを、等価な配列初期化で表す。後半の配列をcompiled programから取得する公開APIを加えるものではなく、型付きslotやhandler factoryの生成はその配列とは別のCPU統合実装が担う。例の整数indexは固定の汎用契約ではなく、branchやInvokeを追加すると変わる。

~~~csharp
using Lumyte.Pipelines;
using Lumyte.Pipelines.Execution;

var module = new CpuPipelineModule("application");
using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("parent");
CpuValue<int> childOutput = builder.SubPipeline("prepare", builder.Input, child =>
{
    CpuValue<int> a = child.Stage("A", child.Input, static value => value + 1);
    _ = child.Stage("B", child.Input, static value => value * 2);
    return a;
});
CpuValue<int> result = builder.Stage("after", childOutput, static value => value + 10);
using CompiledCpuPipeline<int, int> program = builder.Build(result);

CpuSubPipelineInfo boundary = program.SubPipelines[0];
Console.WriteLine($"StageCount={program.StageCount}");
Console.WriteLine($"Id={boundary.Id}, Name={boundary.Name}, ParentId={boundary.ParentId?.ToString() ?? "null"}");
Console.WriteLine($"Entry={boundary.EntryStage}, Exit={boundary.ExitStage}");
Console.WriteLine($"Members={string.Join(",", boundary.Stages)}");
if (program.StageCount != 6 || boundary.Id != 0 || boundary.ParentId is not null
    || boundary.EntryStage != 1 || boundary.ExitStage != 4
    || !boundary.Stages.SequenceEqual(new[] { 1, 2, 3, 4 }))
{
    throw new InvalidOperationException("Unexpected compiled boundary.");
}

// この例の展開後metadataを、等価な配列初期化で表したもの。
PipelineStageDefinition[] stages =
[
    new(new LogicalStageKey("Input")),        // 0: 親入力
    new(new LogicalStageKey("prepare")),      // 1: 子の入口relay
    new(new LogicalStageKey("prepare/1")),    // 2: A
    new(new LogicalStageKey("prepare/2")),    // 3: B
    new(new LogicalStageKey("prepare/exit")), // 4: 子の出口relay
    new(new LogicalStageKey("after")),        // 5: 親の後続
];
PipelineDependency[] edges =
[
    new(0, 1, PipelineCondition.Success),
    new(1, 2, PipelineCondition.Success),
    new(1, 3, PipelineCondition.Success),
    new(1, 4, PipelineCondition.Success), // 子が有効に開始されたこと
    new(2, 4, PipelineCondition.Success), // 選択出力Aが成功したこと
    new(3, 4, PipelineCondition.Always),  // Bも終端になったこと
    new(4, 5, PipelineCondition.Success), // 親は出口の値を使う
];
using var flattenedPlan = new CompiledPipelinePlan(stages, edges);
if (flattenedPlan.StageCount != program.StageCount)
{
    throw new InvalidOperationException("Metadata shape mismatch.");
}

// この例は構築とmetadataの検査まで。ユーザー処理は実行しない。
~~~

この構築例の境界はEntry=1、Exit=4、Stages=[1,2,3,4]になる。選択出力Aのstage 2だけから親stage 5へ直接edgeを張らず、stage 3のBも終端になる出口stage 4を通す点が境界の実体である。配列の各stageは既定のAll join・通常stageであり、出口をcleanupにして失敗後の値公開を許すものではない。

### サブパイプラインとEnvironmentの実行契約

EnvironmentはSingleCommandだけの独立機能ではなく、サブパイプラインの実行scopeへ配送方針を結び付ける共通機構とする。構造を示す`CpuSubPipelineInfo`、依存を進める型付きplan、実行方法を選ぶEnvironment、実Commandを所有する境界runnerを区別する。

- **構築時**: SubPipelineは入口・出口・member・親groupと依存条件を作る。この時点ではEnvironmentもCommandも実行しない。
- **コンパイル時**: 論理Nodeの参照を残し、dispatch対応と境界indexを作る。共通`CompiledPipelinePlan<TEnvironment>`にEnvironment型とdispatch境界を与える。
- **実行時**: root Environmentはinstanceごとに作る。共通planの通常Startまたは境界EnterBoundaryはその型のEnvironmentを受け取る。Commandを開始する境界は、実handlerで派生Environmentを作って子planへ渡す。
- **終了時**: 子の選択値だけでは親を再開しない。全内部終端と実Command結果の観測を経て、親の境界completionへ通知する。親Environment自体を変更していないため、終了時の共有変数復元は不要とする。

すべての論理groupが独立Command境界になるわけではない。既定PerStageは通常のStartで各Nodeの所属scope Environmentを選び、SingleCommandの最外groupだけを境界dispatch indexとして登録する。SingleCommand内の入れ子は同じCommand leaseを継承し、追加のCommand境界を作らない。SingleCommandでは同期処理だけを許可し、StageAsyncを含む子は構築時に拒否する。これはサブパイプライン自体の既定PerStageで非同期処理を禁止する判断ではない。

以下はコンパイル後の表から実行時のBegin／Environment受け渡し／Endまでの具体的な内部実装である。各抜粋は説明対象のクラス内のコードであり、断片を一つのクラスへ連結する例ではない。

#### Nodeの形を保つ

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

#### EnvironmentをNodeへ渡す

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

#### コンパイル後はNode配列と境界表を別に持つ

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

#### 共通planがEnvironment型と境界を認識する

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
            var boundary = new BoundaryCompletion(target, key, callSiteId, environment, completion);
            try
            {
                target.EnterBoundary(key, callSiteId, environment, new PipelineStageCompletionToken(boundary, callSiteId));
            }
            catch (Exception error)
            {
                boundary.End(callSiteId, error, false, false);
                throw;
            }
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

#### Environment切替は命令ではなく、境界表と引数選択として残る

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

#### 子の開始フックから一つのCommandへ入る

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

#### 子Environmentを派生し、元Nodeを同じCommand内で進める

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

#### 終了フックで実Command結果を観測する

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

#### 境界を抜ける際の差し込み処理

共通planは`IPipelineEnvironmentExecutor<TEnvironment>.ExitBoundary`を提供する。実行順は「EnterBoundary → 子の実処理とdrain → 境界completion通知 → ExitBoundary → 親planへの終端通知 → 親の後続」である。CPUのEndが実Command sourceを観測した後に送るcompletionも、この共通出口処理を通る。親の後続stageから出口処理を呼ぶのではない。

- EnterBoundaryへ渡すcompletionは共通planがinterceptする。最初の通知だけが出口処理へ入り、重複・再入通知はfalseを返す。出口処理が戻るまでは親planで境界がactiveのままで、Disposeや後続解放を認めない。
- ExitBoundaryは入口に渡した同じ親Environmentと、実際の境界結果を受け取る。`Error`は元例外、`IsCanceled`は境界自身の取消通知、`SelectedPort`は成功時の出力availabilityを表す。全planの取消要求と境界自身の成功は別であり、既に開始した境界が成功してdrainした場合、出口結果は成功でもplan全体は取消になり得る。
- 成功・失敗・取消・Unavailableの全てで、開始された境界は出口を通る。実行条件の不一致や事前取消で入口へ入らなかった境界には出口を呼ばない。入れ子の論理groupは、それ自体が新しいdispatch境界でなければ追加ExitBoundaryを発生させない。
- 出口処理は同期・非blockingで、通知したthreadで実行する。共通planはthread配置を変更しない。CPUでは通常のEnd通知contextを使う。非同期処理はこのvoid hookへ隠してfire-and-forgetせず、入口側で子の実完了を待ってからcompletionを通知する。
- 出口hookがthrowした場合も親をpendingのまま残さずfaultにする。元の境界faultがあればその元例外を優先する。元faultがなければhookの例外をfaultとして扱い、例外型がOCEでも取消へ変えない。hookは結果を書き換えたり、別completionを受け取って二度親を解放したりしない。
- 既存executorは既定の空ExitBoundaryを使用できる。Environmentとexecutorは借用で、自動Disposeしない。完了通知を保持する側がtokenを残しても、出口観測後のinterceptorはEnvironment／executor／親completion参照を保持し続けない。

共通出口処理の実装は次のとおり。これはNodeではなく一回通知の受け口であり、元Node配列は変更しない。

~~~csharp
private sealed class BoundaryCompletion(IPipelineEnvironmentExecutor<TEnvironment> target, LogicalStageKey key, int id, TEnvironment environment, PipelineStageCompletionToken outer) : IPipelineCompletionSink
{
    private IPipelineEnvironmentExecutor<TEnvironment>? _target = target;
    private TEnvironment? _environment = environment;
    private PipelineStageCompletionToken _outer = outer;
    private int _observed;

    public bool End(int stage, Exception? error, bool canceled, bool port)
    {
        if (Interlocked.Exchange(ref _observed, 1) != 0)
        {
            return false;
        }

        IPipelineEnvironmentExecutor<TEnvironment> receiver = Interlocked.Exchange(ref _target, null)!;
        TEnvironment incoming = _environment!;
        _environment = default;
        PipelineStageCompletionToken completion = _outer;
        _outer = default;
        try
        {
            receiver.ExitBoundary(key, id, incoming, new PipelineBoundaryOutcome(error, canceled, port));
        }
        catch (Exception hookError)
        {
            error ??= hookError;
        }

        return error is not null ? completion.TryFail(error) : canceled ? completion.TryCancel() : completion.TryComplete(port);
    }
}
~~~

利用側executorでは、例えば次の処理を差し込める。`Environment.Trace`は説明用の記録先であり、共有配送policyの上書きではない。この処理は親の後続stageが実行される前に終わる。

~~~csharp
    public void ExitBoundary(LogicalStageKey key, int callSiteId, Environment environment, PipelineBoundaryOutcome outcome)
    {
        if (outcome.Error is not null || outcome.IsCanceled || !outcome.SelectedPort)
        {
            throw new InvalidOperationException("Unexpected sample boundary outcome.");
        }

        environment.Trace.Add($"exit:{environment.Name}");
    }
~~~

#### 共通Pipelinesの公開Environment契約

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
    void ExitBoundary(LogicalStageKey key, int callSiteId,
        TEnvironment environment, PipelineBoundaryOutcome outcome) { }
}

public readonly record struct PipelineBoundaryOutcome
{
    public Exception? Error { get; }
    public bool IsCanceled { get; }
    public bool SelectedPort { get; }
}
~~~

### 構造metadataと有限容量

コンパイル結果とtemplateは、名前だけでなく、子の識別・親子関係・入口・出口・構成stageを不変metadataとして公開する。

- **識別**: Idとstage indexはその定義内だけで有効であり、別programやinstanceを識別するglobal IDではない。名前は診断用で、schedulerは名前の解析で依存を決めない。Stagesには入口・出口・内部controlと入れ子を含める。
- **再展開**: Freeze、Invoke、入れ子、template登録・instance作成で、入口・出口・member・ParentIdを新しいcall-site identityへ対応付ける。不変metadataを共有できても実行状態は共有しない。
- **予約**: 入口・出口・合流controlを含むnode/edge/controlをchecked計数して追加前にPipelineBudgetへ照合する。group metadataの保持量もその有限node数に従い制限し、groupだけが無制限に増える構造にしない。失敗時はstageとgroupの台帳を同じcheckpointへ戻す。

### 公開API差分

比較元は冒頭の固定mainである。下記diffはCPU統合assemblyへの追加である。共通Pipelinesの型付きplanと境界入口は前節に示した。ExecutionのschedulerやGPU送信APIを追加するものではない。既存Stage/StageAsync/Branch/Merge/Invoke/Buildの利用は維持する。

~~~diff
 namespace Lumyte.Pipelines.Execution
 {
     public sealed class CpuPipelineBuilder<TInput>
     {
+        public CpuValue<O> SubPipeline<A, O>(string name, CpuValue<A> input,
+            Func<CpuSubPipelineBuilder<A>, CpuValue<O>> configure, CpuCondition condition = default);
     }
     public sealed class CpuPipelineTemplateBuilder<TInput>
     {
+        public CpuTemplateValue<O> SubPipeline<A, O>(string name, CpuTemplateValue<A> input,
+            Func<CpuSubPipelineBuilder<A>, CpuValue<O>> configure, CpuCondition condition = default);
     }
+    public sealed class CpuSubPipelineBuilder<TInput>
+    {
+        // constructor/Build/Executeは公開せず、親のconfigure callback内でだけ使う。
+        public CpuValue<TInput> Input { get; }
+        public CpuValue<O> Stage<A, O>(string name, CpuValue<A> input, Func<A, O> operation,
+            CpuCondition condition = default);
+        public CpuValue<O> Stage<A, B, O>(string name, CpuValue<A> left, CpuValue<B> right,
+            Func<A, B, O> operation, CpuCondition condition = default);
+        public CpuValue<O> StageAsync<A, O>(string name, CpuValue<A> input,
+            Func<A, CancellationToken, ValueTask<O>> operation, CpuCondition condition = default);
+        public CpuValue<O> StageAsync<A, B, O>(string name, CpuValue<A> left, CpuValue<B> right,
+            Func<A, B, CancellationToken, ValueTask<O>> operation, CpuCondition condition = default);
+        public CpuBranch Branch(string name, CpuValue<bool> decision);
+        public CpuValue<T> Merge<T>(string name, CpuValue<T> left, CpuValue<T> right);
+        public CpuValue<O> Invoke<A, O>(string name, CpuPipelineTemplate<A, O> template,
+            CpuValue<A> input, CpuCondition condition = default);
+        public CpuValue<O> SubPipeline<A, O>(string name, CpuValue<A> input,
+            Func<CpuSubPipelineBuilder<A>, CpuValue<O>> configure, CpuCondition condition = default);
+    }
+    public sealed class CpuSubPipelineInfo
+    {
+        public int Id { get; }
+        public string Name { get; }
+        public int? ParentId { get; }
+        public int EntryStage { get; }
+        public int ExitStage { get; }
+        public IReadOnlyList<int> Stages { get; }
+    }
     public sealed class CompiledCpuPipeline<A, O>
     {
+        public IReadOnlyList<CpuSubPipelineInfo> SubPipelines { get; }
     }
     public sealed class CpuPipelineTemplate<A, O>
     {
+        public IReadOnlyList<CpuSubPipelineInfo> SubPipelines { get; }
     }
 }
~~~

## 検討した代替案

- **templateのInvokeだけを子と呼ぶ**: 既存機構だけで配線できるが、選択出力と無関係な内部仕事を親の次stageが待つ保証や、構造metadataがない。定義再利用と終端境界を別にする。
- **子ごとに別runtime/programをExecuteする**: 既存の一回実行を直接利用できるが、登録・容量・取消・pumpと寿命の所有者が増える。同じ親graphの依存として表現する。
- **全内部stageを一つのhandlerで順次awaitする**: 単純な直列処理には適するが、独立した二つの処理が互いの開始を必要とする場合に並行性を失う。既存scheduler上のDAGを保つ。

## 結果と影響

利用者は複数のCPU処理をprivateな子へまとめ、子全体が終端になった値だけを親へ渡せる。既存のtemplate、一回実行program、親runtimeの責務を保ったまま、入れ子と再利用後にも境界を確認できる。

callbackは構築時に評価されるため、そこに実仕事を直接書かずStage等のoperationへ渡す必要がある。CPUの終端境界とscope Environmentを扱い、SingleCommandでは既存ExecutionのCPU Commandへ配送する。GPU command queueへの送信、GPU完了通知や別schedulerの導入は対象外とする。

受け入れ条件は、選択出力が先に終わっても未使用async兄弟が残る間は親の後続が動かないこと、identity・empty・入れ子・template再展開でも境界とmember識別が正しいこと、非選択処理を実行しないこと、親の兄弟の並行性を維持することである。foreign/default/閉鎖scope、callback失敗、容量・名前失敗後の親状態、取消・失敗と開始済み処理のdrain、同時instanceの独立性を検査する。CooperativeとThreadPoolの実runtime、公開assemblyからの利用、strict trim/NativeAOTの到達経路を確認し、これをGPU送信の検証とは扱わない。

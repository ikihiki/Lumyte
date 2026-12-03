# ADR-CORE-0011: CPUサブパイプラインの全処理終端を親への出力境界にする

- 状態: 採用
- 日付: 2026-12-03
- 基準コミット: `630ef5157a353644574d5199d295f2a275d18b23`
- 変更関係: 独立した追加
- 変更元: [CORE-0010](CORE-0010-cpu-pipeline-execution-builder.md)の型付きCPU構築とtemplateの契約
- 変更対象: 子の構築scope、親への出力境界、構造metadata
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

通常のCPU builderのBuildが返す実行物は親の`CompiledCpuPipeline<TInput,TOutput>`一つであり、公開APIとして子ごとの独立したコンパイル済み実行物は返さない。SingleCommandの内部planも親instanceが所有し、子単体の実行や寿命管理を公開しない。子のnodeと依存edgeを親の論理定義へ展開し、入口・出口とgroup metadataで境界を残す。既定のPerStageではその論理定義を親の一つの`CompiledPipelinePlan`として実行する。SingleCommand指定の子では、論理構造を保持したまま実行用dispatch定義だけを一括化する。平坦化は実行用call siteの配置であって、子の構造や終端条件を消す最適化ではない。template builderのBuild結果にも同じ境界metadataを保存し、Invoke時に親のcall siteへ対応付けるが、template自体を子の実行状態にはしない。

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
- **metadata側**: 下記のEntryStage/ExitStageが、同じ親の論理graph内の入口・出口を示す。依存辺だけの配列ではどのgroupの境界かを表せないため、構造を扱う側はSubPipelinesも併せて参照する。汎用CompiledPipelinePlanへ専用の境界種別を持ち込まず、CPU統合のコンパイル結果がこの対応表を保持する。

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

### 構造metadataと有限容量

コンパイル結果とtemplateは、名前だけでなく、子の識別・親子関係・入口・出口・構成stageを不変metadataとして公開する。

- **識別**: Idとstage indexはその定義内だけで有効であり、別programやinstanceを識別するglobal IDではない。名前は診断用で、schedulerは名前の解析で依存を決めない。Stagesには入口・出口・内部controlと入れ子を含める。
- **再展開**: Freeze、Invoke、入れ子、template登録・instance作成で、入口・出口・member・ParentIdを新しいcall-site identityへ対応付ける。不変metadataを共有できても実行状態は共有しない。
- **予約**: 入口・出口・合流controlを含むnode/edge/controlをchecked計数して追加前にPipelineBudgetへ照合する。group metadataの保持量もその有限node数に従い制限し、groupだけが無制限に増える構造にしない。失敗時はstageとgroupの台帳を同じcheckpointへ戻す。

### 公開API差分

比較元は冒頭の固定mainである。以下はCPU統合assemblyへの追加であり、汎用CoreとExecutionのschedulerやGPU送信APIを追加するものではない。既存Stage/StageAsync/Branch/Merge/Invoke/Buildの利用は維持する。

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

callbackは構築時に評価されるため、そこに実仕事を直接書かずStage等のoperationへ渡す必要がある。CPUの終端境界だけを扱い、command queueへの送信、GPU完了通知や別schedulerの導入は対象外とする。

受け入れ条件は、選択出力が先に終わっても未使用async兄弟が残る間は親の後続が動かないこと、identity・empty・入れ子・template再展開でも境界とmember識別が正しいこと、非選択処理を実行しないこと、親の兄弟の並行性を維持することである。foreign/default/閉鎖scope、callback失敗、容量・名前失敗後の親状態、取消・失敗と開始済み処理のdrain、同時instanceの独立性を検査する。CooperativeとThreadPoolの実runtime、公開assemblyからの利用、strict trim/NativeAOTの到達経路を確認し、これをGPU送信の検証とは扱わない。

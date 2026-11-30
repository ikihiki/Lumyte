# ADR-CORE-0008: 入力に応じた即時構築を同じコンパイル結果へ渡す

- 状態: 採用
- 日付: 2026-11-30
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`

## 背景

呼出しごとに処理の数や接続を選ぶCPU作者は、保存した固定templateだけでは算法を表せない。基準コミットではアプリが条件分岐と関数呼出しを直接行い、型付きの上限検証と回収を共有する構築結果は提供されない。

## 決定

即時形式は呼出しごとに新しいPipelineBuilderを生成し、同じCompileからCompiledPipelinePlanを得る。入力依存の構造はCompile前に確定し、実入力は別のPrepareAsync引数へ渡す。別builder、別結果型、入力を暗黙に抱えるcontainerは追加しない。

### 利用者の変更前・変更後

例は正数では1回、負数では2回の加算を選ぶ。入力10と20についてはtemplateの1回加算と同じ11と21を返すが、同じ型のprogramが同じ構造を意味するとはしない。

~~~csharp
// 変更前: アプリが入力を見て接続を選ぶ。
int output = input < 0 ? checked(input + 2) : checked(input + 1);
~~~

変更後のincrementはIStage<IPipelineContext, int, int>を実装する作者の不変1加算、contextsは空のIPipelineContextを貸すfactoryとする。有限予算、ctの初期化とStage実装は省略する。

~~~csharp
using Lumyte.Pipelines;

foreach (int input in new[] { 10, 20, -10 })
{
    using var builder = new PipelineBuilder<IPipelineContext, int>(
    new PipelineBudget(8, 4096, 2, 1), new("int", 1, "int32", 1, 4));
    var output = builder.Input.Then(increment);
    if (input < 0) output = output.Then(increment);
    using CompiledPipelinePlan<IPipelineContext, int, int> immediate =
        builder.Compile(output);
    using var run = await immediate.PrepareAsync(contexts, input, ct);
    using PipelineResult<int> result = await immediate.ExecuteAsync(run, ct);
    Console.WriteLine(result.Value); // 11、21、-8
}
~~~

~~~text
呼出しの不変入力snapshot → アプリが構造を選択 → 新graph
 → Compile（seal） → CompiledPipelinePlan
 → PrepareAsync(contexts, 同snapshot) → PreparedPipelineRun（評価なし） → plan.ExecuteAsync(run) → PipelineResult
~~~

正常時の寿命を示す。失敗・取消し時は開始済み処理のdrainと回収まで入力とcontexts、plan、builderを保持する。未完了cleanupは同じ台帳で再試行する。

### templateと即時形式の一致点

両形式のCompile結果は同じ型付きprogramであり、root・node・producer・factory・要件と評価境界が一致する。

| 項目 | template形式 | 即時形式 |
| --- | --- | --- |
| 構築 | 専用TemplateBuilder.Buildで一度事前解析 | 入力snapshotに応じて毎回新graph |
| コンパイル | templateをInvoke後、合成graphをCompile | 各構築を同じCompileへ渡す |
| 結果 | CompiledPipelinePlan | CompiledPipelinePlan |
| 実入力 | 毎回PrepareAsyncへ渡す | 構造選択に使ったsnapshotを別引数で渡す |
| 評価結果 | 新runのPipelineResult | 新runのPipelineResult |

ここでは入力束縛済みenvelopeは設けない。即時形式のcompiled programにも実入力を格納しない。構造選択が入力の値へ依存するとき、アプリは同じ不変snapshotを使い、後から別入力へ差し替えてその構造が適切だったと偽らない。選択後のprogram自体は型と上限を満たす別入力でも評価可能である。

### 所属・上限・閉鎖

- **構築**: PortとPipelineEdgeのpayload型、TContext、builder所属は保持する。別graphのport、default/foreign edge、循環、未登録producerと予算超過をCompileで拒否する。
- **閉鎖**: Compile後は追加・二回Compileを拒否し、Compile済みprogramのfactoryやedgeを書換えない。構造を変える次の呼出しには新graphを作る。
- **評価**: schemaなし入力にはMaxInputElementsを使い、全opaque子とrun/node/scope/世代/producerを最初のprocessor前に検査する。実出力もOutputMaxElementsとcompiled上限を照合する。
- **多入力**: 分岐・合流も同じgraphへ登録し、1〜6入力visitorでexact factoryと入力順を保持する。独立評価のValueLeaseを別runへ繋ぎ直さない。

Prepareではprocessorを呼ばず、ExecuteだけがEvaluateAsyncを呼び実際の加算を行う。副作用を伴うStageも同じ順序とし、Prepare時点では結果を公開しない。

### 契約と API 差分

基準コミットには対応するCore APIがない。提案するPipelineBuilderとCompileとCompiledPipelinePlan.PrepareAsyncとExecuteAsyncを即時構築にも使い、新しい公開型・overloadは追加しない。専用templateは事前解析済の算法であり、即時builderも手動StageまたはInvoke(template)から同じCompileへ進む。実行結果interfaceの別名ではない。

## 検討した代替案

- 専用の即時builderと入力束縛済み結果を設ける: 一回の呼出しは短いが、同じ型付きgraphとcompilerを二重管理する。入力と不変programを分離した既存境界を選ぶ。
- Evaluate中に未知nodeを追加する: 入力を見て自由に展開できるが、closed DAGと事前の有限上限を保証できない。構造選択はCompile前に行う。

## 結果と影響

作者は保存した算法と呼出しごとの構造選択を、同じコンパイル結果・評価・回収契約で使い分けられる。毎回のBuildを省略できるという性能保証はしない。

- **受入条件**: templateと即時形式を同じ10・20で評価して11・21を得る。負数の新graphは2nodeを保持し、前runの入力・結果を再利用しない。foreign port、freeze後追加、wrong context・payloadとcross-run leaseを拒否する。
- **検証範囲**: 最小CPU参照モデルと型検査は構築可能性の証拠であり、完全なDAG実装や全非同期失敗経路の実装完了を意味しない。

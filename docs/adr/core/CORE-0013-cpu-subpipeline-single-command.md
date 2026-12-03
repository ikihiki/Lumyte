# ADR-CORE-0013: 同期サブパイプラインを一つのCPU Command内で実行する

- 状態: 採用
- 日付: 2026-12-03
- 基準コミット: `630ef5157a353644574d5199d295f2a275d18b23`
- 変更関係: 独立した追加
- 変更元: [CORE-0010](CORE-0010-cpu-pipeline-execution-builder.md)のExecutionへのstage配送とCPU処理の契約
- 変更対象: サブパイプラインの配送モード、同期の一括実行、論理境界とdispatchの対応
- 継続する判断: 親runtimeの所有、型付き配線、一回実行、有限容量、実完了の観測と開始済み仕事のdrain

## 背景

同期CPU処理を一つのまとまりとして実行する利用者は、各stageを別のCommandへ配送せず、一度のCommand handler呼び出しの中で子の処理を完結させたい。同じExecution runtimeを共有すること、ThreadPoolの並列数を一にすること、一つのWorkflowを使うことだけでは、この実行単位を表せない。

基準のsrc/Core/Lumyte.Pipelines.Execution/CpuNode.csのQueueはrootのcontextへ配送し、CpuWorkNode.csのStartは個々のCPU CommandまたはWorkflowへ投入する。src/Core/Lumyte.Execution/WorkContext.csはVerifyAccessだけを公開し、Commandの識別子や取消tokenを取得するAPIではない。

## 決定

サブパイプラインへPerStageとSingleCommandの配送モードを設け、既定は従来のPerStageとする。SingleCommandでは閉じた同期子graphを既存Executionの一つのCPU Command handler内で実行し、各内部stageのCommand投入を行わない。StageAsyncを含む子は、実行されないbranchや完了済みValueTaskを返す場合も含めて構築時に拒否する。

### 利用者の変更前・変更後

基準APIだけで同じ処理を一つのCommandにするには、一つのStageのdelegateへまとめて書く。以下のmoduleはCpuPipelineModule、usingはSystemとLumyte.Pipelines.Executionとし、ここでは構築部分だけを示す。runtimeの準備・pump・結果観測・停止とprogram Disposeは既存契約を継続する。

~~~csharp
using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("before");
CpuValue<int> output = builder.Stage("combined", builder.Input, static value =>
{
    int prepared = value + 1;
    return prepared * 2;
});
using CompiledCpuPipeline<int, int> program = builder.Build(output);
~~~

変更後は子のstageと依存・構造を残したまま、一つのCommandで実行することを指定できる。新しいmode引数を持たない呼び出しはPerStageのままで、既存の動作を変えない。

~~~csharp
using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("after");
CpuValue<int> output = builder.SubPipeline("combined", builder.Input, child =>
{
    CpuValue<int> prepared = child.Stage("prepare", child.Input, static value => value + 1);
    return child.Stage("finish", prepared, static value => value * 2);
}, executionMode: CpuSubPipelineExecutionMode.SingleCommand);
using CompiledCpuPipeline<int, int> program = builder.Build(output);
~~~

### 実行単位・同期性・配置

SingleCommandは子全体に対する一つの実Command投入であり、同じruntimeを使うという指定の別名ではない。

~~~text
ExecuteAsync → 親root Workflow
 → 子の外部入力・実行条件が揃う
 → 一つのExecution CPU Commandを投入
 → handler内で子の同期nodeを依存順にinline実行
 → Commandの実結果sourceを観測
 → 子の出口条件を親へ通知 → 親の後続
~~~

- **同期限定**: すべての同期Stage入力数とBranch/Merge、値relay、同期template呼び出しを扱う。StageAsyncは未選択branch、Invoke元、入れ子を含む宣言全体で拒否する。ValueTaskの現在の完了状態を見て許可する方式にせず、.Result/Waitや未完了awaitのブロック変換もしない。
- **依存と完了**: 閉じた子graphの判定には既存CompiledPipelinePlanを使い、内部nodeを同期executorで実行する。返った実行がすでに完了していることを確認し、未完了なら不変条件違反として扱う。選択出力だけでなく、未使用の同期副作用やidentity出力、入れ子を含む子全体の終端を待つ。選択出力がskipされた場合は親の依存先もskipとし、default成功や余分なglobal障害へ変換しない。
- **入れ子**: SingleCommandの祖先がある子は、その祖先のCommand内で実行する。内側の宣言がPerStageでも個別Commandを追加せず、最も外側のSingleCommandを一つのdispatch単位とする。PerStageの親に含まれるSingleCommandはその子だけを一括化する。
- **スレッド**: 同期handlerの実行中、内部の処理delegateはそのhandlerと同じ物理スレッドで動く。任意のホストスレッドへの配置を指定するものではなく、実際の配送先は既存runtimeのCPUモードに従う。callbackから勝手に別仕事を起動した場合の実行先まで固定する契約ではない。
- **非ブロック**: 内部の独立branchは同期依存engineの順に進める。同じCommand内で他のbranchや外部処理の完了をブロックして待たない。外部待ちが必要ならPerStageとStageAsyncを用いる。新runtime、scheduler、workerやroot workflowの再帰的ExecuteAsyncを追加しない。

### 障害・取消・所有

子の出力はCommandの実完了を観測するまで親へ公開せず、取消によって実行中の同期callbackを破棄しない。

- **checkpoint**: 内部stageの間で親の取消tokenと親の障害による停止要求を確認し、未開始処理を抑止する。runtimeのStop/CancelPendingについては、既存の開始済みCommandのdrain規則を変更しない。既に開始したSingleCommandは、利用者tokenの取消や親の障害がなければ子のbody全体をdrainする。既に実行中の同期delegateは強制中断せず、返るまで待つ。親の別stageの障害も未開始の子処理へ伝える。
- **実行権限**: privateな同期planへ外部tokenの取消callbackから実行を開始させない。取消通知のスレッドが内部nodeをdrainし、Command外で処理を実行することを防ぐ。
- **障害の分類**: 処理delegateの例外は元の障害として扱う。OperationCanceledExceptionという型名だけで取消へ変えず、実際のsourceのCanceled状態と区別する。障害と取消が重なった場合の障害優先を継続する。
- **所有**: 内部node・slot・planは親instanceが保持し、templateの別instanceと共有しない。親の結果観測・Disposeと登録容量の返却契約を維持し、userのmanaged入力・captureを自動Disposeしない。
- **構築検査**: 不正enum、非同期member、所属違い、名前・容量不足で親へ部分的な子を残さない。入れ子は有限上限を設け、過大な再帰を構築時に拒否する。

### 論理境界とdispatchの表現

論理graphは子の入口・出口・全memberと階層を保持し、実行用dispatch graphだけでSingleCommandのまとまりを縮約する。

- **論理index**: StageCountとSubPipelinesのEntryStage/ExitStage/Stagesは論理定義内の識別である。SingleCommandを選んでも内部stageを診断情報から消さず、入れ子のParentIdと宣言上のExecutionModeを保つ。
- **dispatch**: DispatchStageCountは縮約した親実行planのstage数であり、CPU Commandの投入数ではない。入口・出口や制御nodeを含む論理indexを、そのままdispatch配列のindexとして利用しない。内部の対応付けで最外SingleCommandのmemberを一つの代表へ集約する。
- **再利用**: templateとInvokeは論理slot・group・modeを対応付け、各instanceにprivateなdispatch planと状態を作る。SingleCommand内のbranch/Any合流と真のskip、外側の条件と出口を混同しない。
- **予算**: 論理node/edge/controlに対する既存PipelineBudgetを維持し、縮約を口実に入力の有限容量検査を省略しない。内部planとdispatch用metadata・対応表も、検査済みの有限な論理定義から確保する。

### 公開API差分

比較元は冒頭の固定mainである。既存CPU builderに加え、子scopeの構築とmode指定を持つCPU APIを追加する。以下はmodeと観測に必要な差分の抜粋であり、各builderの他のStage等は省略する。既存のconditionを第四引数とするSubPipeline呼び出しは維持し、modeを明示するoverloadを加える。

~~~diff
 namespace Lumyte.Pipelines.Execution
 {
+    public enum CpuSubPipelineExecutionMode
+    {
+        PerStage = 0,
+        SingleCommand = 1,
+    }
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
+        // 宣言上のmode。SingleCommand祖先のmemberはそのCommand内で実行する。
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

- **ThreadPool並列数を一にする**: 仕事の同時実行数を抑えられるが、一つのCommandや同じ物理スレッドを保証しない。既存runtime設定と子の実行単位を区別する。
- **一つのWorkflow内で各stageを順にawaitする**: 非同期を含められるが、Command内の同期実行とは異なり、独立branch同士の開始待ちも直列化してしまう。今回は同期限定のmodeとする。
- **親のplanをそのままCommandからdrainする**: graphを共有できるが、別スレッドのdrainが子処理を取り出すと同じCommandの保証が崩れる。閉じた子のprivate planを同期executorで進める。
- **専用の子runtimeやschedulerを作る**: 配置を独自に制御できるが、登録・取消・容量・寿命の所有者が増える。既存Execution Commandと依存engineを使う。

## 結果と影響

利用者は同期処理を複数のstageとして宣言しつつ、一つのCommandで実行する単位を指定できる。論理的な子の構造を保ち、親の通常stageやtemplateの一回実行・寿命管理を継続する。非同期処理やCommandの外部待ちを扱う場合にはPerStageを選ぶ責務が増える。

受け入れ条件は、同じスレッドの偶然の再利用ではなく、一つの実Command handlerで内部stageが実行されることを検査することである。通常・template・子scope、同期入力数、入れ子のmode、branch/Anyと選択出力skip、未使用副作用・identity、独立した親仕事、複数instance、無効enumと非同期memberの構築時拒否、容量rollbackを確認する。取消・親障害のcheckpoint、処理の例外とOCEの分類、結果観測とDisposeを検査し、公開assemblyの利用をRelease・strict NativeAOTで実行し、browser trim publishを確認する。性能値やGPU送信・owner配置の保証は含めない。

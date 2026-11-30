# ADR-GRAPHICS-0061: Graphics即時宣言からframe固有のコンパイル結果を生成する

- 状態: 採用
- 日付: 2026-11-30
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`

## 背景

frameごとの描画を組む利用者は、その場で資源とpass・効果を追加し、共通コンパイル結果を得たい。基準コミットのsrc/Graphics/Lumyte.Graphics.RenderGraph/RenderGraph.csとCompiledRenderGraph.csはGraph固有のCompile/Recordを提供し、再利用定義を必須とせず直接組み立てられる。

## 決定

即時実行形式を、frameへ直接宣言してからCompileする「即時宣言／都度構築」とする。各API呼出しでGPUへ送信する方式ではなく、IPipelineDefinitionを作らずともtemplateと同じ資源version・producer依存・有限recipeへ合流する方式である。

### 利用者の変更前・変更後

変更前は基準コミットのRenderGraph.AddPassでcopy callbackを追加する。変更後は同じ4要素copyを共通builderの資源versionと明示useにする。

~~~csharp
// 変更前: graphとtyped sliceは初期化・使用宣言済み。
graph.AddPass("copy", context => context.Commands.CopyBuffer(source, destination));
~~~

sessionとframeは初期化済みで、inputは同frameの4要素の`Device<IntSchema>`である。IntSchemaはint・stride sizeof(int)のISchemaを返す作者schemaとする。

~~~csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Planning;

var builder = frame.Plan;
var source = builder.Buffer<IntSchema, int>(builder.Input(input));
var storage = builder.CreateBuffer<int>(new()
{ Count = 4, Usage = BufferUsage.CopySource | BufferUsage.CopyDestination });
var pass = builder.AddPass("copy");
pass.Read(source, source.Range, new(PipelineStage.Copy, ResourceAccess.CopyRead));
var output = pass.Write(storage, storage.Range, PlanWriteMode.Discard,
    new(PipelineStage.Copy, ResourceAccess.CopyWrite));
pass.Copy(source, source.Range, output, output.Range);
builder.Export(builder.BufferValue<IntSchema, int>(output,
    new(4, new Dictionary<string, object>())));
var result = await frame.CompileAsync(ct);
using var prepared = await result.PrepareAsync(ct);
using var executed = await result.ExecuteAsync(prepared, ct);

executed.Dispose(); // 結果scopeのpinを先に返す。
prepared.Dispose();
await result.RetireAsync();
frame.Dispose(); // Compile成功後は非所有。回収はplanが担当。
~~~

全ownerを取得直後に回収台帳へ登録する。正常時の退役だけを示し、失敗・取消しでは開始済み仕事のdrain・実GPU完了・必要command退役まで入力使用権とownerを保持する。固定ownerのphase pumpは待機中も継続する。

### 直接宣言から結果への変換

~~~text
新しいframe → 同frameのGraphicsPlanBuilder
 → Import（identity・state・version・独立使用権）
 → 資源 / pass / effectの直接宣言 → Export等のroot
 → frame.CompileAsync → CompiledPipelinePlan
 → plan.PrepareAsync（束縛・予約） → plan.ExecuteAsync → 実完了 → 退役
~~~

- **有限性**: frameごとに異なるpass数や構造を選べるが、freeze前に全構造と有限上限を検証・予約する。有限の展開recipeとslotはcompile中に固定し、初期CPU実値はExecuteで埋め、freeze後に未知kernel/edgeを加えない。
- **結果**: Compileはroot/culling・依存順・barrier・配置/binding・保持条件を固定する。native handle・payload実値・GPU完了は別段階であり、既存のprepared/executionへそのまま渡す。

### 資源versionと使用権

直接書く利用者も、型付き展開と同じ所属・保持検査を通す。

- **Import**: viewだけでは使用権や状態を推測しない。独立使用leaseに束縛したdevice世代、physical identity、incoming stage/access/layout・initialized、内容versionとrangeを検証する。
- **write**: 宣言済みinput versionと範囲、discard/preserveから新versionを返し、旧handleを更新しない。別名も同identityで照合し、旧readerや外部readerには順序付け・別配置・明示copyで内容を保持する。
- **所属**: default/foreign/stale、失効view、異frameのPlanValue、未知incoming state、能力不足、上限超過を拒否する。宣言の部分失敗ではframeを無効にし、部分実行しない。
- **予算とbinding**: node/pass/resource数、extent、retained bytesとbindingを確保前に予約する。whole-table物理露出も保持・alias・容量を検査し、直接宣言を免除しない。

### 実行区間と一回権

個別Compileとbatch Compileは同じbuilderのcompile一回権を使い、共通planのExecuteは別のrun一回権を使う。直接宣言だからといって、実行・所有の制約を短絡しない。

- **排他**: 最初のawait前にatomic claimする。同frameの二回Compile、同runの同時Execute、失敗・取消し後の再実行とcompiled/preparedによる再送信を拒否し、次回はsession.CreateBuilderで新しいscopeを得る。
- **区間**: Compileは全体構造を固定し、PrepareAsyncは一回だけ束縛・予約と値非依存の既知準備を行う。初期CPU結果が必要なnative準備はExecute内で完了する。共通planのExecuteがDownload後のCPU評価と次epoch Prepareを進め、actual <= compiled上限を検証する。全CPU値をGPU実行前に評価する義務はない。
- **通常経路**: frame.CompileAsyncで共通planを得てから、そのplan.PrepareAsyncとplan.ExecuteAsyncを順に呼ぶ。別の公開frame実行shortcutは設けない。

### 独立出力と失敗時の回収

当frameのExportはrootの宣言であって、次frameの独立使用leaseではない。

- **出力予約**: 全経路でExport→frame.ReserveImageExport(output)→Compile→共通plan.PrepareAsync→plan.ExecuteAsyncの順に進める。成功後、全最終producer成功・GPU完了・必要command退役を満たしたreservation.AcquireUse()だけで独立使用権を取得する。preparedから公開export ownerを取得しない。
- **受渡し**: 独立useに既知state/versionを伴わせて次frameへ渡す。export元を返してもuseのpinを維持し、全consumerの必要退役までallocation/view/registrationと保持予算を残す。
- **失敗**: 待機取消しをGPU取消しにしない。受理済み・受理不明・進行中mapのownerをsessionに残し、Drainまたは信頼されたdevice世代退役証明による回収へ進む。証明のない有限時間freeを保証しない。
- **cleanup**: command-firstで回収し、失敗を同台帳へ保持する。主例外を隠さず、再試行では成功済返却を繰り返さない。同期Disposeは暗黙waitや隔離中の強制解放をしない。

## 検討した代替案

- 全宣言にIPipelineDefinitionを必須とする: 保存形式は揃うが、そのframeだけの組立てにも再利用定義を要求するため選ばない。
- API呼出しごとに即送信する: 呼出し順を実行順にできるが、全体の依存・culling・alias・bindingをCompileで検査できなくなる。
- Graphを一つのopaque実行nodeにする: 既存記録callbackを残せるが、共通compilerに資源依存と保持が見えなくなる。

## 結果と影響

利用者はframeごとのGraph直書きを維持し、明示的に共通コンパイル結果を得られる。再利用定義の作成は不要だが、入力使用権・有限予算・一回権・失敗回収の責務は維持する。

- **受入条件**: 直接宣言だけではRecord/Submitせず、Compile結果はtemplate展開と同じ契約である。混在producer依存、独立use保持、旧version保存、foreign/stale/default、freeze後追加、二重claimと失敗回収を確認する。
- **検証範囲**: 文書の構造検査と、native統合・GPU画素・性能の検証は分ける。直接宣言による速度改善は一律保証しない。

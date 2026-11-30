# ADR-GRAPHICS-0056: 即時宣言から共通コンパイル結果を生成する

- 状態: 採用
- 日付: 2026-11-30
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`

## 背景

frameごとの描画を組む利用者は、その場で資源とpass・効果を追加し、共通コンパイル結果を得たい。基準コミットのsrc/Graphics/Lumyte.Graphics.RenderGraph/RenderGraph.csとCompiledRenderGraph.csはGraph固有のCompile/Recordを提供し、再利用定義を必須とせず直接組み立てられる。

## 決定

即時実行形式を、frameへ直接宣言してからCompileする「即時宣言／都度構築」とする。各API呼出しでGPUへ送信する方式ではなく、IPipelineDefinitionを作らずともtemplateと同じ資源version・producer依存・有限recipeへ合流する方式である。

### 利用者の変更前・変更後

同じ入力へ一回のぼかしを行う。変更前は固定基準コードで効果を親Graphへ追加し、利用者が記録・送信・待機を接続する。

~~~csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.ImageEffects;

EffectImage output = parent.AppendGaussianBlur(source, 3, 3);
parent.MarkOutput(output.Texture);
using var plan = parent.Compile();
using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
plan.Record(commands);
commands.Finish();
using IGraphicsSubmission submitted = device.Queue.Submit([commands]);
await submitted.WaitAsync();
// GPU完了後にcommand、planを返す。
~~~

変更後は、直接宣言から共通結果を明示的に受け取る。session、予算、device、入力view、独立sourceUseLeaseと既知incoming state/version、GraphicsExecutionModuleの登録・開始は用意済みとし、固定owner phaseを待機中もpumpする。

~~~csharp
using Lumyte.Graphics.Planning;
using Lumyte.Graphics.RenderGraph;
using Lumyte.Graphics.ImageEffects;

var frame = session.CreateFrame();
var graph = frame.AsRenderGraph();
PlanImage input = graph.ImportImage(sourceView, sourceUseLease, description, incoming, contentVersion);
PlanImage output = graph.AppendEffect(new GaussianBlurEffect(3, 3), input);
graph.Export(output);
CompiledGraphicsPlan result = await frame.CompileAsync(ct);
PreparedGraphicsExecution prepared = await result.PrepareAsync(ct);
GraphicsExecution execution = session.CreateExecution(prepared);
await execution.ExecuteAsync(ct);
await execution.RetireAsync();
await result.RetireAsync();
await frame.RetireAsync();
~~~

各ownerは取得直後に回収台帳へ登録する。例の退役は正常時だけを示し、失敗・取消しでは全開始仕事のdrain・GPU完了と必要command退役まで保持する。この例は当frameのoffscreen出力であり、独立画像の公開や暗黙Presentは行わない。

### 直接宣言から結果への変換

~~~text
新しいframe → 同frameのGraph view / GraphicsPlanBuilder
 → Import（identity・state・version・独立使用権）
 → 資源 / pass / effectの直接宣言 → Export等のroot
 → frame.CompileAsync → CompiledGraphicsPlan
 → 最初のepoch Prepare → 明示Execute → 実完了 → 退役
~~~

- **構築**: frame.Planを直接使ってもAsRenderGraph viewを使っても、独立Graphや不透明Runを内包しない。全componentが同じIRへ宣言し、Graph専用allocator/table/二重compileを持たない。
- **有限性**: frameごとに異なるpass数や構造を選べるが、freeze前に全構造と有限上限を検証・予約する。初期CPU評価に依存する有界展開はcompile中に完了し、freeze後に未知kernel/edgeを加えない。
- **効果**: AppendEffectは共通AnalyzeでROI・色・alphaを解析し、確定instanceを一回Lowerする。Graph入口だけ別kernel実装にせず、単項・二項のarityとsource/backdrop順を保つ。
- **結果**: Compileはroot/culling・依存順・barrier・配置/binding・保持条件を固定する。native handle・payload実値・GPU完了は別段階であり、既存のprepared/executionへそのまま渡す。

### 資源versionと使用権

直接書く利用者も、型付き展開と同じ所属・保持検査を通す。

- **Import**: viewだけでは使用権や状態を推測しない。独立使用leaseに束縛したdevice世代、physical identity、incoming stage/access/layout・initialized、内容versionとrangeを検証する。
- **write**: 宣言済みinput versionと範囲、discard/preserveから新versionを返し、旧handleを更新しない。別名も同identityで照合し、旧readerや外部readerには順序付け・別配置・明示copyで内容を保持する。
- **所属**: default/foreign/stale、失効view、異frameのPlanValue、未知incoming state、能力不足、上限超過を拒否する。宣言の部分失敗ではframeを無効にし、部分実行しない。
- **予算とbinding**: node/pass/resource数、extent、retained bytesとbindingを確保前に予約する。whole-table物理露出も保持・alias・容量を検査し、直接宣言を免除しない。

### templateとの混在

直接宣言のproducerを同frameのtyped portへ渡せば、その途中に再利用部品を挿入できる。次例は二段のぼかしであり、先の一回ぼかしと同じ効果の比較例ではない。

~~~csharp
using Lumyte.Pipelines;
using Lumyte.Graphics.Planning;
using Lumyte.Graphics.RenderGraph;
using Lumyte.Graphics.ImageEffects;

// 別の新しいframeで、inputとgraphを既知状態・独立use付きで用意済み。
// templateは同sessionでloop外にBuildした一回ぼかし定義。
PlanImage first = graph.AppendEffect(new GaussianBlurEffect(3, 3), input);
var second = graph.Invoke(template, graph.ImageValue(first));
graph.Export(graph.Image(second));
CompiledGraphicsPlan result = await frame.CompileAsync(ct);
// 以降のPrepare / CreateExecution / Execute / 回収は最初の例と同じ。
~~~

簡易Invokeが供給するcontextはIGraphicsStageContextだけである。より多い能力を要求するtemplateは、適合するtyped context factoryを渡すDeclareで接続し、実行時のサービス探索で不足を補わない。Invokeはtyped nodeとproducerを同じframeへ展開し、別pipelineの結果leaseだけを継ぎ足さない。

### 実行区間と一回権

手動Compileも統合Executeも同じframeの一回権を使う。直接宣言だからといって、実行・所有の制約を短絡しない。

- **排他**: 最初のawait前にatomic claimする。手動Compile後のframe.ExecuteAsync、同時呼出し、失敗・取消し後の再実行とcompiled/preparedによる再送信を拒否し、次回はsession.CreateFrameで新しいscopeを得る。
- **区間**: Compileは全体構造を固定し、PrepareAsyncは一回だけ最初のepochを準備する。唯一のGraphicsExecutionがDownload後のCPU評価と次epoch Prepareを進め、actual <= compiled上限を検証する。全CPU値をGPU実行前に評価する義務はない。
- **通常経路**: resultを手動取得する代わりにframe.ExecuteAsync一回でCompile/Prepare/全実行/正常内部退役を統合できる。同じframeで両方を呼ぶ指定ではない。

### 独立出力と失敗時の回収

当frameのExportはrootの宣言であって、次frameの独立使用leaseではない。

- **出力予約**: 手動経路ではExport→Compile→result.ReserveImageExport(output)→Prepareの順で予約する。preparedから予約済export ownerを取得し、全最終producer成功・GPU完了・command退役後にだけAcquireUseする。統合経路はExecute前のframe.ReserveImageExportを使う。
- **受渡し**: 独立useに既知state/versionを伴わせて次frameへ渡す。export元を返してもuseのpinを維持し、全consumerの必要退役までallocation/view/registrationと保持予算を残す。
- **失敗**: 待機取消しをGPU取消しにしない。受理済み・受理不明・進行中mapのownerをsessionに残し、Drainまたは信頼されたdevice世代退役証明による回収へ進む。証明のない有限時間freeを保証しない。
- **cleanup**: command-firstで回収し、失敗を同台帳へ保持する。主例外を隠さず、再試行では成功済返却を繰り返さない。同期Disposeは暗黙waitや隔離中の強制解放をしない。

### 契約と API 差分

直接宣言の利用順を明確化する整理であり、採用した公開型・メンバーの追加、削除、改名はない。GraphicsFrameScope、GraphicsPlanBuilder、Graph view、CompiledGraphicsPlanの正規宣言をここで重複させず、例は固定基準実装に対する提案APIとして示す。

## 検討した代替案

- 全宣言にIPipelineDefinitionを必須とする: 保存形式は揃うが、そのframeだけの組立てにも再利用定義を要求するため選ばない。
- API呼出しごとに即送信する: 呼出し順を実行順にできるが、全体の依存・culling・alias・bindingをCompileで検査できなくなる。
- Graphを一つのopaque実行nodeにする: 既存記録callbackを残せるが、共通compilerに資源依存と保持が見えなくなる。

## 結果と影響

利用者はframeごとのGraph直書きを維持し、明示的に共通コンパイル結果を得られる。再利用定義の作成は不要だが、入力使用権・有限予算・一回権・失敗回収の責務は維持する。

- **受入条件**: 直接宣言だけではRecord/Submitせず、Compile結果はtemplate展開と同じ契約である。混在producer依存、独立use保持、旧version保存、foreign/stale/default、freeze後追加、二重claimと失敗回収を確認する。
- **検証範囲**: 文書の構造検査と、native統合・GPU画素・性能の検証は分ける。直接宣言による速度改善は一律保証しない。

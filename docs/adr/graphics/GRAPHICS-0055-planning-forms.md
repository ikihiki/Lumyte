# ADR-GRAPHICS-0055: テンプレートと即時宣言を同じframe計画で実行する

- 状態: 採用
- 日付: 2026-11-30
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`

## 背景

描画を組み立てる作者は、2Dのように再利用する処理定義と、RenderGraphのようにframeごとに直接作る宣言を混在させたい。定義のBuild、frameのCompile、native準備、実送信を同じ「実行」と呼ぶと、どこまで再利用でき、いつGPU仕事が始まるかを区別できない。

基準コミットのsrc/Graphics/Lumyte.Graphics.RenderGraph/RenderGraph.csはAddPassとCompileを公開し、CompiledRenderGraph.csはRecordを公開する。型付きtemplateを同じframeへ展開する呼出し例は、基準実装ではなく本判断で採用する構成を示す。

## 決定

計画の作り方をテンプレート形式と即時宣言形式に分け、両方を同じframeの資源version・producer依存・有限recipeへ合流させる。即時宣言はその場で計画を作る意味であり、即時のGPU記録・送信ではない。

### 利用者の変更前・変更後

同じ入力画像へ一回のぼかしを適用する。変更前は基準のGraphへ効果を追加し、利用側が記録・送信・完了待機を接続する。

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

以下の変更後例では、session、device、入力viewと独立use lease、既知のincoming state/version、予算、GraphicsExecutionModuleの登録・開始を初期化済みとする。固定ownerのphase pumpは非同期待機中も継続する。各例は別のframeと使用権を使う選択肢であり、同じ入力leaseを二重移管しない。

#### テンプレート形式

作者は処理の接続を一度Buildし、frameごとの入力を束縛してDeclareする。定義を再利用しても、frame内のinstanceと資源versionは各呼出しの所属を持つ。

~~~csharp
using Lumyte.Pipelines;
using Lumyte.Graphics.Planning;
using Lumyte.Graphics.RenderGraph;
using Lumyte.Graphics.ImageEffects;

// loop外。definitionとtemplateを保持する。
var g = new PipelineGraph<IGraphicsStageContext, Device<ImageSchema>>();
var definition = g.Complete(g.Input.Then(Effects.Stage(new GaussianBlurEffect(3, 3))));
var template = session.Build(definition, pipelineBudget);

// frameごと。同sessionのtemplateへ、新しい入力とcontext bindingを渡す。
var frame = session.CreateFrame();
var contexts = new GraphicsContextFactory(frame);
var graph = frame.AsRenderGraph();
PlanImage input = graph.ImportImage(sourceView, sourceUseLease, description, incoming, contentVersion);
var output = template.Declare(frame.Plan, contexts, graph.ImageValue(input));
graph.Export(graph.Image(output));
await frame.ExecuteAsync(ct);
contexts.Dispose(); // 失敗時はbindingをdrain・回収まで保持する。
// templateは他frameの利用終了まで保持し、その後に返す。
~~~

#### 即時宣言形式

利用者はそのframeの資源・pass・効果を直接追加する。再利用可能なIPipelineDefinitionを用意する義務はないが、所属・予算・freeze・producerの検査は省略しない。

~~~csharp
var frame = session.CreateFrame();
var graph = frame.AsRenderGraph();
PlanImage input = graph.ImportImage(sourceView, sourceUseLease, description, incoming, contentVersion);
PlanImage output = graph.AppendEffect(new GaussianBlurEffect(3, 3), input);
graph.Export(output);
await frame.ExecuteAsync(ct);
~~~

### 二形式の合流と混在

~~~text
定義 → Build → 保持したtemplate ── frameごとのDeclare ─┐
そのframeへの直接Import / pass / effect宣言 ──────────┤
                                                    ↓
          同じframeのsymbolic資源version・依存・recipe
             → Compile → epoch Prepare → Record
             → 明示Submit → 実完了 → 退役
~~~

GraphのInvokeへtemplateとtyped入力を渡せば、即時宣言の途中にもtyped部品を挿入できる。次の混在例は二段のぼかしを行い、一段目を直接宣言し、二段目を上例のtemplateで宣言する。

~~~csharp
// graph、input、templateは同frame/sessionの既知宣言と定義。
PlanImage first = graph.AppendEffect(new GaussianBlurEffect(3, 3), input);
var second = graph.Invoke(template, graph.ImageValue(first));
graph.Export(graph.Image(second));
// 全componentの宣言後、frame.ExecuteAsync(ct)を一回だけ呼ぶ。
~~~

Graphの簡易Invokeが供給するcontextはIGraphicsStageContextである。それ以上の能力を要するtemplateは、適合するtyped context factoryを渡すDeclareを使い、能力不足を実行時のサービス探索で補わない。

### 定義・展開・実行の境界

| 境界 | 確定する内容 | まだ行わないこと |
| --- | --- | --- |
| Complete / Build | 算法、factory、不変capture、typed edge、schemaと要求上限 | frame固有の内容version・binding・送信を固定しない |
| frameへのDeclare／直接宣言 | instance、入力所属、producer依存、有限recipeと転送slot | GPU送信、実Host結果を待つ評価をしない |
| Compile | 全入口のroot・culling・依存順・配置／binding計画 | 未完了GPU結果をCPU値として読まない |
| epoch Prepare | 当該区間のnative資源・table・payload・PSO | 実送信を隠さず、未知recipeを追加しない |
| Record / Submit / 実完了 | 準備済command記録、明示送信、完了確認 | 記録・待機取消しだけを完了と扱わない |

この表は責務の境界であり、実Host評価の全てがCompile前に完了する指定ではない。GPU結果に依存するCPU評価はDownloadと実完了後に再開し、予約済みslotと事前上限の範囲だけで後段区間を進める。

- **定義の保存**: Completeはfactoryと不変パラメーター、型付きedge、schema/extent、producer依存を固定する。
- **templateの挿入**: Invokeは同じgraphへnodeを複製しproducerを付け直す。別pipelineを一nodeとして実行し、結果leaseだけを渡す方式ではない。
- **hostの仕事**: PipelineBuildHostがfactoryを検証・生成し、GraphicsContextFactoryが同frameへ束縛した型付きサービスを呼出しごとに貸す。別のDefine/Compileを実行しない。
- **宣言と実行**: GraphicsPipelineTemplate.Declareは全typed DAG、deferred CPU評価node、GPUの有限recipeと転送依存を同じframeへ登録し、実値でないPlanValueを返す。GPU完了をawaitせず、Hostの実内容を要求しない。frame.ExecuteAsyncが初期CPU評価、全体compile、区間のnative準備、記録・送信・実完了待機と後段CPU評価を進める。CoreのIPipeline.PrepareAsyncはCPUだけのeager評価、またはGPU完了依存のないeager宣言に限定し、混合経路をprocessor開始前のBuild/admissionで拒否する。compiled.PrepareAsyncはnative準備、IStageProcessor.PrepareAsyncは入力がdata-readyになった時の評価であり、全構造の登録操作ではない。

### 再利用できるものとframe固有のもの

- templateは不変の算法・factory・artifact要求を保持する。再利用と、物理allocation・prepared command・完了結果のcache再利用を同一視しない。後者には個別の世代・版・保持・実完了条件が必要である。
- frameごとに入力extent、snapshotと選択、instance、資源version、producer依存、使用leaseを検証する。2Dのdecoder選択や有界展開もこの所属と予算に従い、定義を命令ごとに再Buildする仕組みにはしない。
- 一frameに両形式を宣言した後、同じatomic one-shot権でCompile／統合Execute／共同batchによる記録のいずれかへ進む。消費済frameの再実行や、freeze後の宣言追加を拒否する。
- frame間のGPU画像受渡しは独立使用権を明示する。templateやPlanValueの保持だけでは画像の使用leaseを取得できず、foreign frameの宣言値を接続しない。

### 所有と失敗

sessionの同じ台帳が、両形式の資源identity、予算、部分準備、受理済み／受理不明の仕事を追跡する。templateを別executorとして動かして結果leaseだけを継ぎ足さず、全frameの依存解決を一つにする。

Declareや直接宣言の失敗で無効になったframeは部分実行しない。実行・待機取消しでも開始済み仕事とownerを保持し、GPU完了または信頼された退役証明に基づき回収する。例の正常終了だけを示すDisposeを、失敗時の強制解放へ転用しない。

### APIと受入条件

本整理による公開型・メンバーの追加、削除、改名はない。Build、Declare、Invoke、frameのCompile/Executeは役割を保ち、代表的な呼出し順だけを一箇所で説明する。型の正規宣言を重複させない。

- 同じtemplateを別frameへ再利用し、instance・version・leaseが混ざらないことを確認する。
- 直接宣言とtemplate展開が同じresource producerへ依存し、一つのframe計画で順序・binding・生存期間を解決することを確認する。
- Declare／直接宣言だけではRecord／Submitが発生しないこと、BuildをframeのCompileや実行済み結果のcacheとして扱わないことを確認する。
- mixed CPU/GPUの全構造が先に宣言され、Download後のCPU再開が同じ予約済み計画を使うことを確認する。
- default／foreign／stale入力、context不足、上限超過、freeze後追加、二重claimを拒否し、失敗時のowner保持を両形式で等しく確認する。

## 検討した代替案

- 全てをtemplateへ変換する: 定義の保存は統一できるが、そのframeだけのGraph宣言まで再利用定義の作成を要求する。共通IRへの直接宣言を認める。
- 全てを即時宣言へ書き直す: 単純なframeは書きやすいが、作者が構築したtyped部品の再利用と有界展開を失う。templateの明示展開を残す。
- 両形式を別executorで実行して結果だけを接続する: 資源version・binding・予算・完了台帳が分散するため選ばない。

## 結果と影響

利用者は再利用する算法とframe固有の組立てを選び分け、同じframeで混在できる。定義の保存形式とGPU実行機構を分けるため、即時宣言を即時送信と誤解せずに実行順を追える。

再利用による速度向上やframeのCompile省略を一律に保証しない。実装・GPU動作・性能の成立は文書検査と別に検証する。

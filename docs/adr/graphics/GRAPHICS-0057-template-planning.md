# ADR-GRAPHICS-0057: 再利用するテンプレートから共通コンパイル結果を生成する

- 状態: 採用
- 日付: 2026-11-30
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`

## 背景

算法を再利用する作者は、typed Stageの接続を一度定義し、毎frameの新しい入力を同じ共通計画へ展開したい。基準コミットのsrc/Graphics/Lumyte.Graphics.RenderGraph/RenderGraph.csはGraphを直接組めるが、Graphicsの型付きtemplateをframeへ展開するBuild/Declare境界は提供しない。

## 決定

Completeとsession.Buildで不変の算法をGraphicsPipelineTemplateとして保存し、毎frameのDeclareから共通コンパイル結果を生成する。Buildが返す再利用定義と、frame.CompileAsyncが返すCompiledGraphicsPlanを区別し、GPU送信・native記録済み結果を定義の再利用に含めない。

### 利用者の変更前・変更後

同じ入力画像へ一回のぼかしを行う。変更前は基準コードのGraphに毎回効果を追加し、記録と明示送信を利用側が接続する。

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

変更後は処理の接続をloop外でBuildし、各frameで新しい入力とcontextを束縛する。session、pipelineBudget、GraphicsExecutionModuleの登録・開始、deviceと独立入力使用権は初期化済みとし、固定ownerのphase pumpを待機中も継続する。

~~~csharp
using Lumyte.Pipelines;
using Lumyte.Graphics.Planning;
using Lumyte.Graphics.RenderGraph;
using Lumyte.Graphics.ImageEffects;

// loop外。不変definitionとtemplateを保持する。
var g = new PipelineGraph<IGraphicsStageContext, Device<ImageSchema>>();
var definition = g.Complete(g.Input.Then(Effects.Stage(new GaussianBlurEffect(3, 3))));
GraphicsPipelineTemplate<IGraphicsStageContext, Device<ImageSchema>, Device<ImageSchema>> template =
    session.Build(definition, pipelineBudget);

// frameごと。sourceUseLeaseはこの回専用の独立使用権。
var frame = session.CreateFrame();
var contexts = new GraphicsContextFactory(frame);
var graph = frame.AsRenderGraph();
PlanImage input = graph.ImportImage(sourceView, sourceUseLease, description, incoming, contentVersion);
PlanValue<Device<ImageSchema>> output = template.Declare(frame.Plan, contexts, graph.ImageValue(input));
graph.Export(graph.Image(output));
CompiledGraphicsPlan result = await frame.CompileAsync(ct);
PreparedGraphicsExecution prepared = await result.PrepareAsync(ct);
GraphicsExecution execution = session.CreateExecution(prepared);
await execution.ExecuteAsync(ct);
await execution.RetireAsync();
await result.RetireAsync();
await frame.RetireAsync();
contexts.Dispose();
// 次回は新frame・新context binding・独立入力useでDeclare以降を繰り返す。
// template.Dispose()は全frameの利用終了後に行う。
~~~

全ownerを取得直後に回収台帳へ登録する。正常時だけを示した例であり、失敗時はcontexts、templateと入力使用権を全開始仕事のdrain・GPU完了・必要command退役まで保持する。次frameへ画像を残す場合は、Export後のCompileとPrepareの間にresult.ReserveImageExportを置き、preparedからexport ownerを取得し、成功後のAcquireUseで独立保持する。

### 定義からframe結果への変換

~~~text
Stage / Then / Graph.Invoke / typed visitor
 → Complete（factory・不変capture・typed edge・schema）
 → session.Build（能力・planning契約・有限予算を検証）
 → GraphicsPipelineTemplate（frameをまたぐ算法）
 → 新frameとcontext binding・入力version / lease
 → Declare（同frame IRのinstance・producer・有限recipe）
 → frame.CompileAsync → CompiledGraphicsPlan（そのframeの結果）
 → epoch Prepare → 明示実行 → 実完了 → 退役
~~~

### 定義・展開・評価の境界

定義を保存しても、frame固有の入力・ownerと評価時期を保存済み結果へ混ぜない。

- **定義の保存**: Completeはfactoryと不変パラメーター、型付きedge、schema/extent、producer依存を固定する。
- **templateの挿入**: Invokeは同じgraphへnodeを複製しproducerを付け直す。別pipelineを一nodeとして実行し、結果leaseだけを渡す方式ではない。
- **hostの仕事**: PipelineBuildHostがfactoryを検証・生成し、GraphicsContextFactoryが同frameへ束縛した型付きサービスを呼出しごとに貸す。別のDefine/Compileを実行しない。
- **宣言と実行**: GraphicsPipelineTemplate.Declareは全typed DAG、deferred CPU評価node、GPUの有限recipeと転送依存を同じframeへ登録し、実値でないPlanValueを返す。GPU完了をawaitせず、Hostの実内容を要求しない。frame.ExecuteAsyncが初期CPU評価、全体compile、区間のnative準備、記録・送信・実完了待機と後段CPU評価を進める。CoreのIPipeline.PrepareAsyncはCPUだけのeager評価、またはGPU完了依存のないeager宣言に限定し、混合経路をprocessor開始前のBuild/admissionで拒否する。compiled.PrepareAsyncはnative準備、IStageProcessor.PrepareAsyncは入力がdata-readyになった時の評価であり、全構造の登録操作ではない。

- **構成の保持**: Stage/Then、Graph.Invoke、多入力visitorは作者のfactoryとtyped edgeを保ち、既知Stage型のswitchやopaque Runへ変換しない。Buildは能力、schema、Describeの上限とchecked予約を検証し、GPU/転送factoryが事前計画できなければ失敗する。
- **GPUの宣言可能性**: IGraphicsStagePlanningFactoryはsymbolic入力と不変captureから全有限recipeを宣言する。Describeの件数だけでは任意imperative PrepareAsyncを計画可能としない。実Host結果を要求せず、GPU awaitやCPUによるDevice bytes読出しを許さない。
- **deferred CPU**: CPU専用factoryはdeferred processor wrapperで同じDAGへ登録できる。実評価は入力がdata-readyになった時点で行い、Download後のCPU結果は予約済slotと事前ExtentExprの範囲だけを埋める。actual <= compiledを再検査し、freeze後の未知pass/kernel/edgeを拒否する。
- **Coreとの区別**: CPU専用IPipelineの一般的なeager評価は有効なままである。Graphics混合経路だけをeager Core Prepareで代用せず、非対応経路はprocessor開始前に拒否する。

### 毎frameの所属と混在

同じtemplateの各Declareは、新しいinstance、入力extent、snapshotと選択、資源version、producer依存、独立使用leaseとcontext bindingを持つ。

- **所属**: device世代・frame・期限・schema/extent・producer・binding identityと全opaque子をadmissionで照合する。default/foreign/stale、失効入力、能力不足や予算超過を拒否し、部分宣言失敗ではframeを実行しない。
- **能力**: 簡易Graph.InvokeはIGraphicsStageContextだけを供給する。複合contextは作者が型付きfactoryを明示したDeclareで渡し、暗黙サービス探索で能力を補わない。
- **混在**: 直接宣言で作ったPlanImageをgraph.ImageValueでtyped入力へ射影して同frameのtemplateへ渡せる。Invokeはnodeとproducerを同じgraphへ展開するので、別runの結果leaseを接続する境界ではない。

~~~csharp
// 別の新frame。graph/inputは同frame、templateは上の保持済み定義。
// 二段のぼかし。一段目は直接宣言、二段目はtemplateを使用する。
PlanImage first = graph.AppendEffect(new GaussianBlurEffect(3, 3), input);
var second = graph.Invoke(template, graph.ImageValue(first));
graph.Export(graph.Image(second));
CompiledGraphicsPlan result = await frame.CompileAsync(ct);
// 最初の例と同じ一回のPrepare / CreateExecution / Executeへ渡す。
~~~

2Dのdecoder選択や有界展開も、この定義とframe instanceの区別に従う。例えばDrawingPipelineDefinition2Dは入力全体の構造解析・選択・任意typed IRへのdecodeと元順の合流を保持し、毎入力のsnapshot-bound選択を同frameへ展開する。命令ごとの再Build、command種類による強制分割、外側で独立Pipelineを順次実行する方式にはしない。

### 再利用・所有・失敗

再利用できるのは不変の算法・factory・artifact要求であり、allocation・prepared command・完成画像のcache再利用は別契約である。

- **再利用の範囲**: 物理cacheには世代・版・保持・実完了条件が必要である。template保持だけでは画像use leaseを得ず、in-flight資源を書換えず、異frameのPlanValueも接続しない。毎frameのCompileやbackend準備費用がなくなるとは保証しない。
- **一回権**: 一frameの直接宣言とtemplate展開を集めた後、同じatomic one-shot権で手動Compile、統合Executeまたは共同batch記録へ進む。二重claim、freeze後追加と失敗・取消し後の再実行を拒否し、次回は新frameを作る。
- **owner**: sessionの同じidentity・予算・回収台帳が部分準備と受理済み／受理不明の仕事を追跡する。入力lease、context、templateを利用終了前にDisposeせず、独立export/useのpinも最後のconsumer退役まで残す。
- **失敗**: 待機取消しはGPU取消しでない。実GPU完了または信頼されたdevice世代退役証明に基づく回収までownerと予算を隔離・保持する。後続epoch失敗で先行外部writeをrollbackせず、全体atomic性にはprivate targetと最終commit・追加予算を要求する。
- **cleanup**: command-firstで回収し、cleanup失敗を同台帳に残して成功済返却を繰り返さず再試行する。同期Disposeは暗黙waitや使用中・隔離中の強制freeをしない。

### 契約と API 差分

固定基準コミットに対する提案宣言として、再利用定義の型だけをここで正規所有する。GraphicsDeviceSession.Buildの所有はsessionのままとし、同メソッドや共通結果型を再宣言しない。採用したシグネチャ・契約の追加、削除、改名はない。

~~~diff
 namespace Lumyte.Graphics.Planning
 {
+    public sealed class GraphicsPipelineTemplate<TContext, A, O> :
+        IGraphicsPlanSource<TContext, A, O>, IDisposable where TContext : class
+    {
+        // definitionのcontext要件を保持。別pipelineを実行するopaque nodeではない。
+        // 全node/edge・CPU deferred評価・GPU recipe/transfer slotを予算予約後に登録。
+        // Host未評価でも完了でき、freeze後に未知pass/kernelを追加しない。
+        public PlanValue<O> Declare(GraphicsPlanBuilder builder,
+            IPipelineContextFactory<TContext> contexts, PlanValue<A> input);
+        public void Dispose();
+    }

 }
~~~

- **template**: GraphicsPipelineTemplate<TContext, A, O>は同じcontextのIGraphicsPlanSourceを実装する。RenderGraphの簡易Invokeは同frameのIGraphicsStageContextだけを供給し、それ以上の能力を要求するtemplateを受け取らない。複合contextでは型付きfactoryを渡すDeclareを使う。factory/processorは公開契約であり、外部作者も同じ宣言・検証を通す。DeviceをCPU可読にせず、Deviceを含むbundleも再帰的に制限し、Graphics能力のviewから宣言を追加する。

## 検討した代替案

- 全てを直接宣言へ書き直す: 単純なframeは短いが、作者のtyped算法と有界展開を再利用できなくなる。
- Buildでframeのcompiled結果やnative commandを固定する: 再利用を強く見せられるが、毎回の入力version・instance・leaseと複数epochの遅延値を扱えない。
- templateを独立executorとして実行する: 内部処理を隠せるが、混在frameのproducer・binding・寿命を全体解析できない。

## 結果と影響

作者は算法を一度Buildし、利用者は毎frameの新しい所属・入力でDeclareできる。Build結果はGraphicsPipelineTemplate、両形式のframeコンパイル結果はCompiledGraphicsPlanとなり、再利用と一回実行を混同せず組み合わせられる。

- **受入条件**: 同templateを別frameで再利用してinstance/version/leaseを混ぜず、直接宣言とのproducer依存を一つの計画で解く。Declareは全構造を登録し、GPU await・実Host読出し・Record/Submitをしない。
- **混合経路**: 初期CPUとDownload後CPUをdeferし、全manifestを先に固定する。非plannable stageのBuild拒否、能力・上限・所属の検証、actual超過とfreeze後構造追加の拒否を確認する。
- **検証範囲**: 文書だけで実装・GPU動作・性能を認定しない。template再利用による速度向上、frame Compile省略、native cache共有は一律保証しない。

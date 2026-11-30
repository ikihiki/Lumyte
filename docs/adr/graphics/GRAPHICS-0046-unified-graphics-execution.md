# ADR-GRAPHICS-0046: 描画・型付き処理・画像効果を一つのGPU実行計画へ統合する

- 状態: 採用
- 日付: 2026-11-27
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`
- 変更関係: 一部変更
- 変更元: 下記「過去の判断との関係」に対象節と継続範囲を示す。
- 変更対象: GPU処理の展開、資源と引数登録表の所有、準備時期、送信と退役を共通の計画へ集約する。
- 継続する判断: 不変の描画記録、描画順、画素と色の意味、C#転送配置、明示的な送信、GPU完了までの資源保持。

## 背景

2D・3D描画と画像効果を組み合わせる作者が、入口ごとに分散したGPU準備と所有権を一つの計画で扱えるようにする。

- **利用者の負担**: 入出力だけでなく、資源宣言・引数登録・準備・解放を接続する必要があり、部品ごとにGPU資源とtableを所有すると効果実装と寿命管理が重複する。
- **基準コードの効果**: 基準コミットの src/Graphics/Lumyte.Graphics.ImageEffects/ImageEffectDefinition.cs の AppendPassesはRenderGraphを受け取る。EffectGpuPass.csが一時画像とpassを作り、EffectPreparationContext.csが固定資源を保持する。
- **基準コードの分散準備**: src/Graphics/Lumyte.Graphics.Drawing2D/Execution/DrawingArgumentPlan2D.cs が描画引数とupload、src/Graphics/Lumyte.Graphics.RenderGraph/GraphShaderResourceOwner.cs がlive passのtableを準備する。ここでは共通計画に集約する所有境界を扱い、個別frontendの構成APIは定義しない。
- **統合する理由**: 共通ArgumentTablePlanの利用だけでは資源identity・生存期間・完了判定は揃わないため、呼出し口を残しつつ計画と実行機構を共通化する。

## 決定

型付きPipelineと画像効果を、同じ資源と引数の宣言を持つ共通GPU実行計画で評価・準備・実行する。共通の型・計画・所有・実行を決め、frontend固有の入力形式と方式選択は対象外とする。

- **Stageの依存**: 各StageがGPU・Execution等の必要能力をcontext型で宣言し、Pipeline本体は具象サービスに依存しない。
- **入口**: Pipelineは型付き算法、効果は画像の意味を宣言する。上位frontendも同frameへ宣言できるが、共通実行基盤はその入力形式や方式選択を所有しない。
- **変換**: 効果は領域と色を解析した後、一つのLower実装から共通passを宣言する。
- **実行の責務**: 資源、引数table、barrier、準備、送信、実完了、退役を共通実行基盤へ集約する。
- **移行**: 既存実装と利用側を直接変更し、ソース・バイナリ互換、旧実行器、旧効果実装、互換facade、不透明な旧callback wrapperを残さない。
- **低水準境界**: Graphics抽象とnative backendを共通基盤と明示interop segmentで使う。管理対象componentに独立allocator・table・送信経路を作らせず、直接systemも共同hostの台帳から送信する。

### 利用者の変更前・変更後

画像効果作者は、Graphへのpass追加と資源保持から、解析と共通宣言だけの実装へ移行する。変更前は基準コミットの src/Graphics/Lumyte.Graphics.ImageEffects/ImageEffectDefinition.cs の作者実装境界である。

~~~csharp
// 変更前：基準コードの抽象メンバー。
public abstract EffectImage AppendPasses(EffectPreparationContext context,
    Lumyte.Graphics.RenderGraph.RenderGraph plan, ReadOnlySpan<EffectImage> inputs);
~~~

変更後の効果作者は副作用のないAnalyzeと共通宣言だけのLowerを実装する。呼出し側は次の提案APIで型付きDAGを同じframeへ宣言する。

~~~csharp
using Lumyte.Pipelines;
using Lumyte.Graphics.Planning;
using Lumyte.Graphics.ImageEffects;

var g = new PipelineGraph<IGraphicsStageContext, Device<ImageSchema>>();
var blurred = g.Input.Then(Effects.Stage(new GaussianBlurEffect(3, 3)));
using var template = session.Build(g.Complete(blurred), pipelineBudget);
var contexts = new GraphicsContextFactory(frame);
// inputは同frameへimport済みDevice<ImageSchema>宣言。
var result = template.Declare(frame.Plan, contexts, frame.Plan.Input(input));
frame.Plan.Export(result);
await frame.ExecuteAsync(ct);
contexts.Dispose(); // 失敗時はdrain・回収まで保持する。
~~~

session、shader、入力の独立使用lease、有限予算、GraphicsExecutionModuleの登録と開始・固定owner pumpは初期化済みとする。Deviceは画素ではなく配置とproducer依存であり、借用allocationの所有権を移さない。同期Disposeは暗黙待機しない。二画像合成はsource、backdrop順の二入力Stageであり単項Thenへ接続できない。

### 責務と全体図

入口の意味論・型付き処理・GPU資源計画を分け、実行と所有権だけを共通化する。

### 入口から実行までの見取り図

各入口の記述を個々の資源・pass・引数へ展開し、同じframeの共通計画に合流させる。

~~~text
RenderGraphのresource/pass宣言 ─────────────────────┐
Effect定義 → 要求領域・色の解析 → 一回のLower ──────┤
Canvas/scene → 型付き入力buffer束 → Drawing Pipeline ─┼→ 共通の資源version/use/pass/argument宣言
PipelineのStage/Then → template展開 → processor ───┘
    → Compile: culling・依存順・配置とbinding計画
    → Prepare: native資源・table・payload・PSO/binding
    → Record → 明示Submit → 実GPU完了 → commandとownerの退役
~~~

- **共通IR**: native commandではなく、producer、内容version、view/range、stage/access/layout、typed argument recipeを持つ宣言である。
- **CPUとGPUの違い**: CPU stageは入力ready後にCPU値を計算する。Graphics stageのplanning factoryはGPU仕事の有限recipeを宣言し、この時点ではCPU結果の取得もGPU上のdraw/dispatchも行わない。
- **実行主体**: 各Stageが型付きcontextから必要なサービスを要求し、CPU処理やExecutionへの配送を選ぶ。Pipeline本体はGPU・Executionの具象型へ依存しない。Graphics実行hostは別接続の固定ownerから明示送信と完了待機を担う。
- **例の読み方**: 変更後の例は採用する全体契約を説明する。初期化済みのframe、kernel、schema、入力の使用leaseを省略し、上位のAsRenderGraphやEffects.Stageと、低水準の宣言APIを区別する。基準ソースの実在APIは「変更前」と明記する。

### 共通計画と所有者

意味論scene、型付き値依存、GPU資源依存を区別したまま、同じ実行基盤で照合する。

- **入口の責務**: sceneは何を描くか、Pipelineはどの算法を接続するか、RenderGraphはGPU資源とpassをどう使うかを宣言する。一意味論nodeと一GPU passの一対一対応は要求しない。
- **sessionの所有**: GraphicsDeviceSessionがdevice世代、artifact/pipeline/sampler cache、資源identity、予算、退役台帳を所有する。global singletonにはしない。
- **frameの所有**: GraphicsFrameScopeが一frameの宣言、内容version、使用lease、実行区間、登録要求を保持する。subscopeは制限viewであり、独立allocator・登録表plan・送信権を持たない。
- **依存方向**: 一般的な型付きDAG・lease・評価と回収はCoreへ置く。Coreは画像・device型とExecutionRuntimeへ依存せず、Executionを使うStageだけがその型付きサービスへ依存する。
- **接続**: Graphics部品は共通builderへ初期CPU計算、GPU処理、明示Upload/Downloadを宣言する。独立runのleaseを再帰的なPrepareで継ぎ足さない。
- **部品の拡張**: 公開IStageは不変factoryを持つ。factoryの要求申告を検証してからprocessorを作る。CPU processorは入力leaseを読み不変出力を公開し、Graphics planning factoryは事前にkernel・resource use・argumentsのrecipeを追加する。GPU完了依存なしのeager宣言ではGraphics processorも宣言scopeを使える。外部作者にも同じ契約を適用し、既知型switchで組込み専用経路を作らない。
- **構築と再利用**: Stageと単項Thenは同じnode追加で、呼出しごとに別nodeを作る。再利用するfactory/artifact一式を定義時に固定する。同じPortはproducerを共有し、多入力Stageで分岐・合流する。foreign graph、cycle、freeze後の変更を拒否する。Buildは算法・schema・artifactを固定し、frameのInvokeは同一scopeへ有限個のinstanceを作る。

### 過去の判断との関係

主要判断はGPU実行基盤の統合である。次の一部を変更し、既存ADRの判断本文は保持する。

- **[GRAPHICS-0015](GRAPHICS-0015-render-graph.md#決定)の「責務と実装範囲」「実用版の所有権とculling」**
  - **変更**: RenderGraph独自のcompile・一時資源・記録ownerを共通実行計画へ移す。
  - **維持**: 宣言に基づく依存・barrier・生存判定、明示送信。

### 参照根拠の区分

本ADRの根拠は冒頭の固定基準コミットに存在する過去ADRとソースに限定し、追加提案の契約と実在APIを区別する。

- **過去の判断**: 前節の過去ADRと対象節を使い、変更範囲と継続範囲を分ける。
- **Graphics抽象**: src/Graphics/Lumyte.Graphics.Abstractions/IGraphicsCommandBuffer.cs、IRenderEncoder.cs、IGraphicsQueue.cs、QueueSubmitDesc.cs、IGraphicsSubmission.cs、IGraphicsSwapchain.cs、IGraphicsSurfaceFrame.cs、IGraphicsSemaphore.cs の記録・明示同期・所有契約を使う。
- **実行と表示**: src/Core/Lumyte.Execution/ExecutionRuntime.cs のpump、src/UI/Lumyte.UI.Application/UiHostPresenter.cs の取得・準備・表示順序を使う。Planningの新APIは本ADRの追加設計であり、基準実装の機能とは扱わない。

## 検討した代替案

- 独立した実行器をadapterで接続する: 既存の実装境界を保てるが、効果実装、資源配置、table確定、完了判定の分散が残るため選ばない。
- typed処理をなくしRenderGraphだけにする: resource依存は表せるが、CPU値を含む型付き部品交換と非描画処理の再利用を失う。入口を分け、実行基盤だけを統合する。

## 結果と影響

効果の実装を一つにし、各入口が同じ資源・引数・完了契約で構成できるようにする。

- **得られる効果**: 重複管理と不整合な所有境界をなくす。table数やpass数を一律に減らす保証ではない。
- **移行の負担**: 実装と利用側を一緒に変更し、custom effect、独自batch、DI登録、shader payload接続も書き換える。互換adapterや二重実行経路を維持しない。
- **依存方向**: Coreの型付き構築からGPU/Executionへの具象依存を除き、各Stageと接続assemblyが必要サービスへ依存する。共通Graphics計画の上にRenderGraph・画像効果・Drawing2Dを置く。RenderGraphとtyped Graphicsの循環を作らず、Resources連携は共通sessionへartifact leaseとpublication snapshotを供給する。
- **検証の分離**: CPU構造・所有権、native統合、GPU画像、Browser/AOTを別に確認する。文書検査だけで実装成立・画素一致・速度改善を認定しない。
- **不足時の扱い**: 数値予算、対応backend、filter集合は構築時に明示する。黙った省略や別方式への切替を認めない。

# ADR-GRAPHICS-0049: 型付きPipelineの構築・能力・値の所有契約を分離する

- 状態: 採用
- 日付: 2026-11-30
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`
- 変更関係: 一部変更
- 変更元: [RESOURCES-0001](../resources/RESOURCES-0001-typed-pipelines.md#型の解決と責務)の一般Stage配置案。
- 変更対象: 一般DAG・context・評価と回収をCoreへ分離する。
- 継続する判断: 借用と公開後の保持、失敗時cleanup再試行。

## 背景

型付き処理の作者は、必要な能力を失わずに部品を接続し、失敗した非同期評価の値も安全に回収する必要がある。基準コミットにはLumyte.Pipelinesの実装はなく、GPUやExecutionを必要としないCPU処理にも使える構築境界を追加する。

## 決定

contextを型引数として構築から評価まで保持し、Coreが値の所属・有限予算・回収を管理する。Stageだけが必要なサービス能力へ依存し、Core hostへGraphicsやExecutionRuntimeを必須にしない。

### 利用者の変更前・変更後

変更前の基準コミットには一般Pipeline APIがない。同じCPU変換はアプリの関数として接続できるが、型付きfactoryの構築・lease・予算の共通境界は持たない。NormalizeとAdjustは同じアプリ提供の純粋CPU変換とする。

~~~csharp
// 変更前：アプリによる逐次CPU関数呼出し。存在しない旧Pipeline APIは使わない。
var result = Adjust(Normalize(input));
~~~

変更後はCPUだけの定義を段階的に構築し、不変templateを再利用する。cpu.Normalize/AdjustはIPipelineContextを要求する作者Stage、contextsはCPUサービスだけを貸す作者factory、inputは有限の不変CPU値である。

~~~csharp
using Lumyte.Pipelines;

var g = new PipelineGraph<IPipelineContext, CpuValue>();
var normalized = g.Input.Then(cpu.Normalize);
var definition = g.Complete(normalized.Then(cpu.Adjust));
using var host = new PipelineBuildHost(pipelineBudget);
using var pipeline = host.Build(definition);
var result = await pipeline.PrepareAsync(contexts, input, ct);
// resultとその依存は評価結果の使用終了まで保持し、共通lease回収契約で返す。
~~~

CpuValueはICpuPipelineValueを満たす作者の値であり、Host/Deviceやownerを含めない。初期化と結果leaseの具体的な利用処理は省略するが、失敗時にもcontextsをdrain完了まで保持する。GPU・GraphicsDeviceSession・ExecutionRuntimeは不要である。

### Pipelineの型と所有契約

Stageは型付きcontextと入出力で接続し、全呼出しを同じprovenance・予算・回収契約へ載せる。

### 型付きcontextとCoreの公開境界

Stageが必要とするサービスをcontext型へ固定し、Coreの評価・所有権とサービス供給を分離する。

- **要求の型**: IStage<in TContext, A, O>は必要サービスだけをinterfaceで要求する。TContextは参照型、payload A/Oはinvariantとする。IStageFactoryとIStageProcessorもcontextだけを反変にする。
- **接続の方向**: IGraphicsStageContextだけを要求するStageは、それを継承するIGraphicsExecutionContextのgraphへ接続できる。逆方向と必要能力のないgraphへの接続はコンパイルエラーにする。複数能力は作者がcomposite interfaceを明示し、Stage列からinterfaceのunionを自動推論しない。
- **要件の保持**: PipelineGraph<TContext, TInput>、Port<TContext, T>、読み取り専用IPipelineDefinition<in TContext, A, O>、IPipelineとtemplate/Invokeまでcontext要件を保持する。class自体はvariantにしない。definitionは反変、factoryを引数に取るvisitorは共変とし、型付きfactoryとedgeの受渡しでもvarianceを成立させる。1〜6入力は同じ一つのTContextを使う。
- **構築と呼出し**: factoryのconstructorがshader/artifactなど不変のbuild依存をcaptureし、CreateはStageBuildContextだけを受ける。毎回のframe/ExecutionサービスはPrepareAsyncの独立したTContext services引数で受け、processor fieldへ保存しない。StagePreparationContextは非genericのlifecycle境界とし、invariantな`StagePreparationContext<TContext>`で反変性を壊さない。
- **型保証の範囲**: context型が保証するのは宣言されたサービス能力のavailabilityであり、security sandboxではない。factory constructorへの明示依存注入は自由であり、captureされたruntime依存までgraphの型制約が検出・禁止するとはしない。graph側でRuntime利用を型付き契約として制御するStageは、constructor captureだけで済ませずIExecutionStageContextのinvocation capabilityを必須にする。
- **実行の選択**: 純粋CPU Stageは空のIPipelineContextだけを要求できる。Execution利用StageはIExecutionStageContextを要求し、そのサービスでdispatchとawait後の再開を行う。Core hostに必須runtime引数・型判定・サービス探索・隠れたschedulerを置かず、起動・停止を引き受けない。
- **供給と権限**: `IPipelineContextFactory<out TContext>`が呼出し単位のbindingを貸す。bindingのlifecycle authorityは要求検証・opaque値検証・owner台帳への接続だけを担い、サービス取得口ではない。純粋CPUではauthorityを省略でき、その場合opaque値を拒否する。Graphicsでは同frameのauthorityを必須にし、公開前にownerを必ず台帳へ登録する。contextの型検査はframe所属・scope期限の動的検証を代替しない。CoreのOwnとauthorityのOwnは同じ台帳への一回の移管であり、二重所有・二重Disposeを作らない。binding.Disposeは使用leaseの返却だけで、GPU使用中のownerを解放しない。
- **native ownerとの区別**: GraphicsDeviceSessionのGraphicsExecutionModuleと固定owner pumpは、Stageが任意にExecutionを使う契約とは別接続である。本判断だけでframeのnative hostからExecutionRuntimeが不要になるとはしない。
- **宣言の受渡し**: IPipelineDefinitionのvisitorは1〜6入力それぞれのStage overloadでcaptured factoryそのものと同じarityの型付き入出力edgeを宣言順に渡す。Build/Declareはそのexact factoryのCreateとprocessorへ同じ入力順を伝え、二項Compositeや三項Paint/Contributeを単項へ型消去しない。型名や診断descriptionからfactoryを再構築せず、不変パラメーターを保持する。
- **template展開**: 別構築へ挿入するtemplateは同一graphへ展開してproducerを付け直す。独立PrepareAsyncの結果leaseを再帰的に接続しない。
- **backendとCoreの責務**: context factoryはinvocationサービスを明示供給する。Coreは要求検証、processor生成、入力admission、出力検証、scope閉鎖と失敗時回収を所有する。processorはrun間共有なのでawaitを跨いでも再入可能とし、invocation状態を可変fieldへ保持しない。
- **所属検査の期限**: 入力に含まれる全opaque子のframe・世代・producer所属は、最初のCPU processorを呼ぶ前のadmissionで検査する。出力は公開前、GPU宣言viewは各操作前に再検証し、不正入力でCPU副作用を先に起こさない。
- **CPUとopaque値**: CPUのRead/Publishとbackendの不透明な宣言参照を分ける。lifecycle scopeはhostが貸した正確なbindingだけへ結び付け、失効scope・foreign input・二重出力を拒否する。
- **検証の迂回禁止**: generic Read/Publishもbinding authorityの値検証を通す。Graphics便宜APIを使わなくても全opaque子のframe所属とread producer依存を照合する。独立ownerは公開前に失敗しても回収台帳へ残す。
- **再帰bundle**: DeviceとDeviceを含むbundleはCPU可読にしない。任意objectをreflection探索せず、対応するbundleが全ての子を列挙する。IImmutablePipelineInputは不変metadataの宣言であり、Device不在の証明ではない。
- **CPU作者契約**: 独自payloadはICpuPipelineValueで、Host・Device・ValueLease・ownerなど所属や寿命を持つ値を再帰的に含まないことを申告する。Deviceを含む構造はbundle契約で渡す。
- **宣言viewの寿命と予約**: GPU宣言viewとpassもinvocationへ束縛する。終了後の追加を拒否し、各操作の前に宣言数と保持量を予約する。宣言失敗時はframeを無効化し、部分計画を実行しない。

### lease・予算・非同期失敗の共通保証

型付きサービスへ変更しても、全ての評価を同じprovenanceと回収台帳で管理する。

- **provenance**: ValueLeaseは生成run・node・scope・世代とproducerを保持する。既定値、期限切れ、foreign run/node、無関係な出力の再公開を拒否し、generic経路にも同じ検証を適用する。borrowした入力を新しい所有出力として偽装しない。
- **scope**: StagePreparationContextのRead/Publish/Ownは一invocationだけ有効である。入力leaseは評価完了まで借用し、出力は公開前から独立ownerを登録する。終了後の読書き・二重Publishを拒否し、結果lease保持中は必要な依存とbindingを生存させる。
- **application入力の個数**: schemaのないIImmutablePipelineInputのElementCountを1と推測しない。PipelineBudget.MaxInputElementsへ有限の上限を明示し、Buildはその上限でDescribeする。入力admissionで超過をprocessor開始前に拒否する。中間の動的metadataにはproducerのOutputMaxElementsを要求し、同期・非同期の出力公開でもその上限を照合する。scalarとschema由来のextentは別に扱う。Graphicsのsession.BuildとDrawingPipelines.BuildもPipelineBudgetを明示引数で受け取り、不変templateへ捕捉する。Describeと実入力admissionは同じMaxInputElementsを使い、GraphicsPlanningBudgetのnative予算から推測しない。
- **上限**: build時のDescribeからcompiled上限を固定する。実入力によるactual requirementsは各項目でactual <= compiledを要求し、超過を確保・宣言前に拒否する。node数、値の保持bytes、schema extent、pass/resource数、in-flightとcacheのpeakを別計上し、追加前に有限予算を予約する。
- **失敗と取消し**: 最初の失敗で後続の開始を止めても、既に開始した全ての非同期処理をdrainし、その出力とownerを回収する。一つのawait失敗や待機取消しで兄弟taskを置き去りにしない。cleanup失敗でも主例外と未返却owner・予約を保持し、成功済み返却を繰り返さず同じ台帳から再試行する。bindingとサービスはdrain・回収まで生存させる。

### 契約と API 差分

以下は固定基準コミットに対する提案宣言であり、基準実装の機能とは扱わない。既存wire ABIと借用allocationの所有権は維持し、呼出し側も新しい宣言・所有契約へ移行する。

~~~diff
 namespace Lumyte.Pipelines
 {
+    public interface IPipelineContext;
+    public interface IStage<in TContext, A, O> where TContext : class
+    { IStageFactory<TContext, A, O> Factory { get; } }
+    public interface IStageFactory<in TContext, A, O> where TContext : class
+    {
+        StageRequirements Describe(StageInputDescriptions inputs);
+        IStageProcessor<TContext, A, O> Create(StageBuildContext build);
+    }
+    public interface IStageProcessor<in TContext, A, O> : IDisposable where TContext : class
+    {
+        // 入力data-ready後の評価。全DAG登録の代用にしない。
+        ValueTask<ValueLease<O>> PrepareAsync(StagePreparationContext lifecycle,
+            TContext services, ValueLease<A> input, CancellationToken cancellationToken);
+    }
+    // 2〜6入力もcontextだけ反変。同じTContextを全入力に適用する。
+    public interface IStage<in TContext, A, B, O> where TContext : class
+    { IStageFactory<TContext, A, B, O> Factory { get; } }
+    public interface IStageFactory<in TContext, A, B, O> where TContext : class
+    {
+        StageRequirements Describe(StageInputDescriptions inputs);
+        IStageProcessor<TContext, A, B, O> Create(StageBuildContext build);
+    }
+    public interface IStageProcessor<in TContext, A, B, O> : IDisposable where TContext : class
+    {
+        ValueTask<ValueLease<O>> PrepareAsync(StagePreparationContext lifecycle, TContext services,
+            ValueLease<A> a, ValueLease<B> b, CancellationToken cancellationToken);
+    }
+    // 例の三入力Contributeもpayload型を消さずに接続する。
+    public interface IStage<in TContext, A, B, C, O> where TContext : class
+    { IStageFactory<TContext, A, B, C, O> Factory { get; } }
+    public interface IStageFactory<in TContext, A, B, C, O> where TContext : class
+    {
+        StageRequirements Describe(StageInputDescriptions inputs);
+        IStageProcessor<TContext, A, B, C, O> Create(StageBuildContext build);
+    }
+    public interface IStageProcessor<in TContext, A, B, C, O> : IDisposable where TContext : class
+    {
+        ValueTask<ValueLease<O>> PrepareAsync(StagePreparationContext lifecycle, TContext services,
+            ValueLease<A> a, ValueLease<B> b, ValueLease<C> c, CancellationToken cancellationToken);
+    }
+    // 4入力もfactory/Create/processorを同じarityで保持する。
+    public interface IStage<in TContext, A, B, C, D, O> where TContext : class
+    { IStageFactory<TContext, A, B, C, D, O> Factory { get; } }
+    public interface IStageFactory<in TContext, A, B, C, D, O> where TContext : class
+    {
+        StageRequirements Describe(StageInputDescriptions inputs);
+        IStageProcessor<TContext, A, B, C, D, O> Create(StageBuildContext build);
+    }
+    public interface IStageProcessor<in TContext, A, B, C, D, O> : IDisposable where TContext : class
+    {
+        ValueTask<ValueLease<O>> PrepareAsync(StagePreparationContext lifecycle, TContext services,
+            ValueLease<A> a, ValueLease<B> b, ValueLease<C> c, ValueLease<D> d, CancellationToken cancellationToken);
+    }
+    // 5入力もfactory/Create/processorを同じarityで保持する。
+    public interface IStage<in TContext, A, B, C, D, E, O> where TContext : class
+    { IStageFactory<TContext, A, B, C, D, E, O> Factory { get; } }
+    public interface IStageFactory<in TContext, A, B, C, D, E, O> where TContext : class
+    {
+        StageRequirements Describe(StageInputDescriptions inputs);
+        IStageProcessor<TContext, A, B, C, D, E, O> Create(StageBuildContext build);
+    }
+    public interface IStageProcessor<in TContext, A, B, C, D, E, O> : IDisposable where TContext : class
+    {
+        ValueTask<ValueLease<O>> PrepareAsync(StagePreparationContext lifecycle, TContext services,
+            ValueLease<A> a, ValueLease<B> b, ValueLease<C> c, ValueLease<D> d, ValueLease<E> e, CancellationToken cancellationToken);
+    }
+    // 6入力もfactory/Create/processorを同じarityで保持する。
+    public interface IStage<in TContext, A, B, C, D, E, F, O> where TContext : class
+    { IStageFactory<TContext, A, B, C, D, E, F, O> Factory { get; } }
+    public interface IStageFactory<in TContext, A, B, C, D, E, F, O> where TContext : class
+    {
+        StageRequirements Describe(StageInputDescriptions inputs);
+        IStageProcessor<TContext, A, B, C, D, E, F, O> Create(StageBuildContext build);
+    }
+    public interface IStageProcessor<in TContext, A, B, C, D, E, F, O> : IDisposable where TContext : class
+    {
+        ValueTask<ValueLease<O>> PrepareAsync(StagePreparationContext lifecycle, TContext services,
+            ValueLease<A> a, ValueLease<B> b, ValueLease<C> c, ValueLease<D> d, ValueLease<E> e, ValueLease<F> f, CancellationToken cancellationToken);
+    }
+    public sealed class StageBuildContext; // build寿命だけ。不変captureと予算を検証する。
+    public sealed class StagePreparationContext
+    {
+        // 全経路でprovenance、opaque子、producerを照合する。scope終了後は拒否。
+        // Deviceを含むbundleはCPU Read不可。authorityが存在してもこの禁止は変わらない。
+        public T Read<T>(ValueLease<T> value);
+        // backend用宣言view。Bindで結んだ同一authority以外は拒否。CPU bytesは公開しない。
+        public T ReadDeclaration<T>(ValueLease<T> value, IStageLifecycleAuthority authority);
+        public ValueLease<T> Publish<T>(T value);
+        public void Own(IDisposable owner);
+    }
+    public interface IPipelineContextFactory<out TContext> where TContext : class
+    { IPipelineContextBinding<TContext> Bind(StagePreparationContext lifecycle); }
+    public interface IPipelineContextBinding<out TContext> : IDisposable where TContext : class
+    {
+        TContext Services { get; }
+        IStageLifecycleAuthority? Authority { get; }
+    }
+    public interface IStageLifecycleAuthority
+    {
+        // サービス取得機能は持たない。確保前にactual <= compiledを検証する。
+        void Validate(StageRequirements compiled, StageRequirements actual);
+        void ValidateRead<T>(T value);
+        // 全opaque子のprovenance・frame/世代・producer readを検証/登録する。
+        void ValidateDeclarationRead<T>(T value);
+        void ValidatePublication<T>(T value);
+        void Own(IDisposable owner);
+        // Coreはtokenの内部をreflection探索しない。正確なauthority/bindingでvalidatorを呼ぶ。
+        // 未登録種別・default/foreign/stale tokenは最初のprocessorより前に拒否。
+        void ValidateDirectory(IPipelineResourceDirectory directory);
+    }
+    public interface IPipelineResourceDirectory; // CPU可読値ではない不透明token。
+    public interface ICpuPipelineValue;
+    public interface IPipelineBundle
+    {
+        // default値を含む全ての子を一回ずつ列挙。深さ16・総数64を上限とする。
+        // authority発行directory tokenだけは登録済validatorで全entryを検証する。
+        // token自体は1子。内部entryは専用有限予算へ課金し、未走査を許可しない。
+        void VisitChildren(IPipelineBundleVisitor visitor);
+    }
+    public interface IPipelineBundleVisitor { void Child<T>(T value); }
+    public readonly record struct PipelineBundle<A, B>(A First, B Second) : IPipelineBundle;
+    public sealed record PipelineBudget
+    {
+        public PipelineBudget(int maxNodes, long maxHostBytes, int maxInFlight);
+        // schema-freeなapplication metadataの個数を上限付きで受け入れる。
+        // 省略時は任意個数を1と仮定せず、有限上限が必要な構築を拒否する。
+        public PipelineBudget(int maxNodes, long maxHostBytes, int maxInFlight, long? maxInputElements);
+        public long? MaxInputElements { get; }
+        public int MaxNodes { get; }
+        public long MaxHostBytes { get; }
+        public int MaxInFlight { get; }
+    }
+    public sealed class PipelineBuildHost : IDisposable
+    {
+        // GPU/Execution具象依存なし。processor生成とCore台帳を所有する。
+        public PipelineBuildHost(PipelineBudget budget);
+        public IPipeline<TContext, A, O> Build<TContext, A, O>(
+            IPipelineDefinition<TContext, A, O> definition) where TContext : class;
+        public void Dispose();
+    }
+    public interface IPipeline<TContext, A, O> : IDisposable where TContext : class
+    {
+        // eager CPU評価またはGPU完了依存なしの同frame宣言だけ。
+        // Download後のCPU評価等はBuild/admissionでprocessor開始前に拒否する。
+        // bindingをdrain・回収まで保持する。混合実行はtemplate.Declareを使う。
+        ValueTask<PipelineResult<O>> PrepareAsync(IPipelineContextFactory<TContext> contexts,
+            A input, CancellationToken cancellationToken = default);
+    }
+    public readonly record struct PipelineEdge<T>(int Index);
+    public interface IPipelineDefinitionVisitor<out TContext> where TContext : class
+    {
+        // captured factoryと正確なtyped edgeを渡す。多入力も同じcontext。
+        void Stage<A, O>(IStageFactory<TContext, A, O> factory,
+            PipelineEdge<A> input, PipelineEdge<O> output);
+        void Stage<A, B, O>(IStageFactory<TContext, A, B, O> factory,
+            PipelineEdge<A> a, PipelineEdge<B> b, PipelineEdge<O> output);
+        void Stage<A, B, C, O>(IStageFactory<TContext, A, B, C, O> factory,
+            PipelineEdge<A> a, PipelineEdge<B> b, PipelineEdge<C> c, PipelineEdge<O> output);
+        void Stage<A, B, C, D, O>(IStageFactory<TContext, A, B, C, D, O> factory,
+            PipelineEdge<A> a, PipelineEdge<B> b, PipelineEdge<C> c, PipelineEdge<D> d, PipelineEdge<O> output);
+        void Stage<A, B, C, D, E, O>(IStageFactory<TContext, A, B, C, D, E, O> factory,
+            PipelineEdge<A> a, PipelineEdge<B> b, PipelineEdge<C> c, PipelineEdge<D> d, PipelineEdge<E> e, PipelineEdge<O> output);
+        void Stage<A, B, C, D, E, F, O>(IStageFactory<TContext, A, B, C, D, E, F, O> factory,
+            PipelineEdge<A> a, PipelineEdge<B> b, PipelineEdge<C> c, PipelineEdge<D> d, PipelineEdge<E> e, PipelineEdge<F> f, PipelineEdge<O> output);

+    }
+    public interface IPipelineDefinition<in TContext, A, O> where TContext : class
+    {
+        PipelineEdge<O> OutputEdge { get; }
+        void Visit(IPipelineDefinitionVisitor<TContext> visitor);
+    }
+    public sealed class PipelineGraph<TContext, TInput> where TContext : class
+    {
+        public Port<TContext, TInput> Input { get; }
+        // 二入力/三入力ともedgeとfactoryを型付きで保持し、framework tupleへの型消去はしない。
+        public Port<TContext, O> Stage<A, O>(IStage<TContext, A, O> stage, Port<TContext, A> input);
+        public Port<TContext, O> Stage<A, B, C, O>(IStage<TContext, A, B, C, O> stage,
+            Port<TContext, A> a, Port<TContext, B> b, Port<TContext, C> c);
+        public Port<TContext, O> Stage<A, B, O>(IStage<TContext, A, B, O> stage,
+            Port<TContext, A> a, Port<TContext, B> b);
+        public Port<TContext, O> Stage<A, B, C, D, O>(IStage<TContext, A, B, C, D, O> stage,
+            Port<TContext, A> a, Port<TContext, B> b, Port<TContext, C> c, Port<TContext, D> d);
+        public Port<TContext, O> Stage<A, B, C, D, E, O>(IStage<TContext, A, B, C, D, E, O> stage,
+            Port<TContext, A> a, Port<TContext, B> b, Port<TContext, C> c, Port<TContext, D> d, Port<TContext, E> e);
+        public Port<TContext, O> Stage<A, B, C, D, E, F, O>(IStage<TContext, A, B, C, D, E, F, O> stage,
+            Port<TContext, A> a, Port<TContext, B> b, Port<TContext, C> c, Port<TContext, D> d, Port<TContext, E> e, Port<TContext, F> f);
+        public Port<TContext, O> Invoke<A, O>(IPipelineDefinition<TContext, A, O> definition,
+            Port<TContext, A> input);
+        public IPipelineDefinition<TContext, TInput, O> Complete<O>(Port<TContext, O> output);
+    }
+    public sealed class Port<TContext, T> where TContext : class
+    { public Port<TContext, O> Then<O>(IStage<TContext, T, O> stage); }
 }
 namespace Lumyte.Pipelines.Execution
 {
+    // 任意のStageサービス。CoreではなくExecution接続assemblyが所有する。
+    public interface IExecutionStageContext : IPipelineContext
+    { ExecutionRuntime Execution { get; } }
 }
~~~

- **未実装設計との区分**: [RESOURCES-0001](../resources/RESOURCES-0001-typed-pipelines.md#型の解決と責務)の型付きStageをResourcesへ置く案とは異なり、一般DAGとcontext型の要件をCoreへ分離する。同ADRの構築から公開まで・所有権と解放で示す借用と公開後の保持、失敗時cleanup再試行は継続する。基準コミットで同ADRは提案であり、これは旧設計との差分であって実在するCore Pipeline APIの削除ではない。

## 検討した代替案

- Core hostへExecutionRuntimeとruntime capability castを必須化する: 単一hostへ配送を集められるが、CPUだけの構成にも具象依存を強制し、能力不足を実行時まで隠す。Stageの型付き要件と明示bindingを選ぶ。

## 結果と影響

contextを型引数として構築から評価まで保持し、Coreが値の所属・有限予算・回収を管理する。Stageだけが必要なサービス能力へ依存し、Core hostへGraphicsやExecutionRuntimeを必須にしない。

- **型の受入条件**: 小さい要求のStage・factoryを豊かなcontextへ接続でき、逆方向・能力不足・異なるpayload・要件を失ったInvokeはコンパイルエラーになることを確認する。1〜6入力とtemplateでも同じ契約を確認する。CPUのみの構成はGPU/Executionを供給せず評価できる。factory/processorの反変性とdefinition visitorの二重反変位置もC# compilerで確認し、native統合の成立とは分ける。

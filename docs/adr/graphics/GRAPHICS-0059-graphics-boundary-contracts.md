# ADR-GRAPHICS-0059: 相互に参照するGraphicsの公開境界を一つの契約にまとめる

- 状態: 採用
- 日付: 2026-11-30
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`

## 背景

Graphicsの作者は、builder・frame・compile結果・送信台帳が互いを引数や戻り値として使う公開境界を、一つの契約として理解する必要がある。型を機能別に宣言すると相互参照が循環し、利用する前提を順に読めない。

## 決定

同じ所有台帳を接続する相互参照型を一つの公開契約に集約する。型付きCoreの契約を前提にし、frontend固有の効果・Graph・2D宣言や機能別の算法は含めない。

### 利用者の変更前・変更後

基準コミットには一般Core programからGraphicsへ射影する公開境界がない。変更後はCoreの検証済みprogramを公開visitor経由で同frameへ展開し、資源・version・binding・区間を加えたGraphics固有の結果へ進める。新しい公開bridgeを追加するが、第二の実行器は作らない。

### 共通実行基底と内部backend

CompiledPipelinePlanは実行方法を所有する。GPU builderのCompileは型付き宣言からinternal sealed CompiledGraphicsPlan<TContext, A, O>を生成し、戻り値をpublic CompiledPipelinePlan<TContext, A, O>とする。Coreの既定compilerもinternal CPU派生を同じ基底で返す。Graphics assemblyだけがGPU資源計画・barrier・native Submit/Wait・epoch・退役をoverrideで実装し、Core assemblyはGraphics型を参照しない。

~~~csharp
using Lumyte.Pipelines;
using Lumyte.Graphics.Planning;

using var builder = session.CreateBuilder<IGraphicsStageContext, Device<ImageSchema>>(
    pipelineBudget, inputDescription);
var output = builder.Invoke(template, builder.Input);
using CompiledPipelinePlan<IGraphicsStageContext, Device<ImageSchema>, Device<ImageSchema>> plan =
    builder.Compile(output);
builder.Dispose(); // 移管後もplanのcaptureと予約は有効。
using var run = await plan.PrepareAsync(contexts, input, ct);
using var result = await plan.ExecuteAsync(run, ct);
~~~

sessionと固定owner pump、有限予算、入力の独立使用権は初期化済みとする。Prepareはactual <= compiled・所属・authorityを検証し既知資源と有限slotを予約するだけで、CPU Stage評価・Submit・Presentをしない。ExecuteがCPU/GPU処理と必要な実完了を進める。GPU出力はopaqueのままなのでresult.ValueによるCPU画素読出しは禁止し、画像の独立保持はframeの論理export予約を使う。

- **全frameの合成**: templateの定義metadataとfactoryを同じframeへ展開する公開authoring extension Declareは維持する。これは実行済みCore結果の変換ではない。直接native passと複数template invocationを同じIRへlowerし、frame.CompileAsyncはinternal GPU派生の共通基底を返す。独立Core.Execute結果のforeign leaseを継ぎ足さない。
- **backend選択**: session.CreateBuilderがGraphics backendを選び、そのCompile hookが内部派生を生成する。CPU専用factoryも同じGPU派生内のdeferred nodeとして保持する。未知拡張や非plannable GPU factoryは評価前に拒否する。一般Core Compileの実行結果を第二のGPU executorへ変換する手順はない。
- **検査とlowering**: visitorはexact factory、1〜6入力の型付きedge、有限要求を保持する。DeclareCompiledとGraphicsEdgeMapはcompiler内部だけに置き、public consumerはそれらを呼ばない。型名switch、object payload、global registryでfactoryを再構築しない。
- **閉じたframe**: CompileAsyncはCompiledPipelinePlan<IPipelineContext, PipelineUnit, PipelineUnit>を返す。frameへ明示登録済みの複合context bindingは内部invocationごとに保持し、自動union推論をしない。Core基底のprotected constructorは検証済PipelineProgramに加えてclosedContextsとclosedInputを受けるoverloadも持ち、public PrepareAsync(ct)はその明示bindingへ委譲する。未束縛planではこのoverloadを拒否する。typed Compile結果は必ずcontexts,input付きPrepareを使う。
- **再利用**: 専用の事前解析済templateは再挿入でき、CPU compiled planはReusable、typed/Unitを含むbound GPU compiled planはSingleUseを宣言する。どちらも共通run identity・一回Execute claim・有限予算・結果pin・RetireAsyncを守る。

### Declareのpinと挿入transaction

DeclareはCore Invokeと同じatomic pinを公開PipelineProgram.ImportTemplateで取得する。template.Disposeとの競合はpin取得成功なら有効、閉鎖後なら追加前に拒否する。返ったprogram自己参照をGraphics builderのprivate capture台帳へ登録し、以後のloweringはそのpinned payloadだけを読む。public templateのflagやVisitを後から呼んで有効性を取り直さない。

- **成功**: 全typed node/producer/slot mapを同builderへ登録した時だけDeclareをcommitする。取得済programとartifact pinはbuilderが所有し、Compile成功でcompiled stateへ一回移す。builder.Disposeやcaller template.Disposeは移管済みownerを失効させない。最後のpinはplanの結果/run/実仕事退役後に返し、返却失敗はpublic plan.RetireAsyncの台帳に残す。
- **失敗**: node・slot map・producer identity・pin・node/bytes予約の追加分だけをrollbackし、既存graphを維持する。program.Dispose/RetireAsyncで最後の所有leaseを返し、未完了cleanupとその予約はGraphics builder/sessionの到達可能台帳へ残しpublic builder.RetireAsyncまたはsession.DrainAsyncで再試行する。rollback不能時はFailedSealedへ移し、追記・Declare・Compileを拒否する。foreign/borrowed artifactを返却しない。

### GPU builderとcompiled stateの所有

session.CreateBuilderは有限Core予算と作者inputDescriptionを受け、公開GraphicsPipelineBuilderを返す。generic派生は同じTContext・入力型を保持し、Unit特殊化だけが直接GPU宣言用の引数なしCompileを提供する。そのconstructor入力はCoreの明示Unit記述と照合し、Plan.Inputで登録する各実入力のschema/extentとは区別する。通常のCompile(output)は継承したCore入口であり、戻り値は常にCoreのCompiledPipelinePlanである。

- **単一owner**: Planは非所有のGPU宣言viewである。予算、identity、authority、IR、export予約、compile一回権は派生builderへ集約し、独立したframe shellや第二compilerを置かない。
- **移管**: Compile成功で全captureと保持context、IR、予約台帳を内部compiled stateへ一度だけ移す。旧PlanValueと予約のidentity・世代は維持し、builder.Dispose後も実行・export取得を可能にする。書込みはfreeze後拒否する。
- **binding**: context factoryは宣言時のbuilder identityと、移管後の私有compiled ledger、正確なrunを照合する。破棄されたbuilder objectの生存をExecuteの条件にしない。
- **export**: Export→builder.ReserveImageExport(output)→Compile→Prepare→Execute→AcquireUseの順を守る。予約はbuilderを越えて生存し、独立use pinはplan退役後もconsumer返却まで維持する。
- **回収**: 成功後は結果/run返却からplan.RetireAsyncへ進む。builder.RetireAsyncは移管前の失敗資源だけを扱い、失敗ownerはsession台帳からも再試行可能にする。borrowしたnative allocationを解放しない。
- **batch**: AddBuilderは未compileのbuilderだけを登録し、Seal/Compile入口で全builderをatomic claim/freezeする。重複登録、sealed builder、個別Compileとの併用を拒否する。単一queue・単一epochの全体planのExecute内部でcoordinatorが実Submitと完了待機を行い、個別Executeを先にawaitしない。複数epochはoffscreen実行・独立export予約/use・新builderへのhandoffへ分離する。

### 型付きedgeの射影手順

次はinternal DeclareCompiled内部の単項visitor callbackの本文である。factory、a、outputはIPipelineDefinitionVisitor.Stageから受け取り、program、builder、contexts、mapは同じ宣言scopeにcaptureする。programはDeclare入口で公開PipelineProgram.ImportTemplate(template, validatedInputDescription, budget)から取得し、Core発行snapshot・入力形式/上限・予算を検証する。外部Stage作者も同じ公開宣言だけでplanning factoryを実装できる。

~~~csharp
// callback: Stage<X, Y>(IStageFactory<TContext, X, Y> factory,
//                       PipelineEdge<X> a, PipelineEdge<Y> output)
var description = program.DescribeNode(program.NodeOf(output));
var requirements = description.Requirements;
if (factory is IGraphicsStagePlanningFactory<TContext, X, Y> planning)
    map.Add(output, planning.Declare(builder, contexts, map.Get(a)));
else
    map.Add(output, builder.DeferCpu(factory, description, contexts, map.Get(a)));
// 全callback後: map.Get(program.OutputEdge)を返す。
~~~

DeferCpuは拡張要件が空でCPU可読な入出力だけを受け、未知要件や不透明な直接評価を拒否する。DeferCpuは受け取ったdescription.InputsとRequirements、typed factoryの入出力、事前解析済上限と挿入入力の一致を照合し、公開StageBuildContext constructorを使い、最終compiled planの所有確定時にprocessorを生成する。

~~~csharp
// DeferCpu内。factoryとcompiledは型付きcompiler引数であり、Core private APIは使わない。
var build = new StageBuildContext(compiled.Inputs, compiled.Requirements);
var processor = factory.Create(build);
// processorはnode所有台帳へ登録。plan.Execute内で入力data-ready後にEvaluateAsyncを呼び、
// binding・scopeとactual <= compiledを照合し、全consumer終了後にDisposeする。
~~~

入力がdata-readyになってからexact processorを実行し、Describe上限とscopeを毎回照合する。2〜6入力も同arityのDeferCpuとplanning.Declareへ入力順を保って渡す。公開callbackの本文でobject表や型名selectorへ変換しない。

### Graphicsへの能力と所有の接続

一般CPU programはこのGraphics境界を経ず評価できる。Graphicsに射影する場合だけ、同frame authorityと固定ownerを必要とする。

- **接続の方向**: IGraphicsStageContextだけを要求するStageは、それを継承するIGraphicsExecutionContextのgraphへ接続できる。逆方向と必要能力のないgraphへの接続はコンパイルエラーにする。複数能力は作者がcomposite interfaceを明示し、Stage列からinterfaceのunionを自動推論しない。

- **供給と権限**: `IPipelineContextFactory<out TContext>`が呼出し単位のbindingを貸す。bindingのlifecycle authorityは要求検証・opaque値検証・owner台帳への接続だけを担い、サービス取得口ではない。純粋CPUではauthorityを省略でき、その場合opaque値を拒否する。Graphicsでは同frameのauthorityを必須にし、公開前にownerを必ず台帳へ登録する。contextの型検査はframe所属・scope期限の動的検証を代替しない。CoreのOwnとauthorityのOwnは同じ台帳への一回の移管であり、二重所有・二重Disposeを作らない。binding.Disposeは使用leaseの返却だけで、GPU使用中のownerを解放しない。

- **native ownerとの区別**: GraphicsDeviceSessionのGraphicsExecutionModuleと固定owner pumpは、Stageが任意にExecutionを使う契約とは別接続である。本判断だけでframeのnative hostからExecutionRuntimeが不要になるとはしない。

- **検証の迂回禁止**: generic Read/Publishもbinding authorityの値検証を通す。Graphics便宜APIを使わなくても全opaque子のframe所属とread producer依存を照合する。独立ownerは公開前に失敗しても回収台帳へ残す。

- **再帰bundle**: DeviceとDeviceを含むbundleはCPU可読にしない。任意objectをreflection探索せず、対応するbundleが全ての子を列挙する。IImmutablePipelineInputは不変metadataの宣言であり、Device不在の証明ではない。

- **CPU作者契約**: 独自payloadはICpuPipelineValueで、Host・Device・ValueLease・ownerなど所属や寿命を持つ値を再帰的に含まないことを申告する。Deviceを含む構造はbundle契約で渡す。

- **application入力の個数**: schemaのないIImmutablePipelineInputのElementCountを1と推測しない。PipelineBudget.MaxInputElementsへ有限の上限を明示し、Buildはその上限でDescribeする。入力admissionで超過をprocessor開始前に拒否する。中間の動的metadataにはproducerのOutputMaxElementsを要求し、同期・非同期の出力公開でもその上限を照合する。scalarとschema由来のextentは別に扱う。Graphics builderのconstructorはPipelineBudgetを明示引数で受け取り、Compileまで同じ有限予算を使う。Describeと実入力admissionは同じMaxInputElementsを使い、GraphicsPlanningBudgetのnative予算から推測しない。

### schema・CPU内容・不透明値の発行

schema tagはISchemaで示し、要素型はBufferSchemaBinding<TSchema,TElement>の明示引数から決める。関連型を推測する仕組みや型名registryは置かない。binding constructorがschema identity/versionとelement型・strideを固定し、Host.Create、ReadHost、ImportBuffer、ReadBuffer、Buffer/BufferValueとPublishが同じ対応を検証する。Bufferの型引数を明記する経路では、入力tokenへ保持した登録bindingとの一致を検証し、castで再解釈しない。

HostはcanonicalなCPU snapshotをコピーして発行し、ReadHostは有効scopeでその読取専用内容を返す。ImageSchemaのCPU内容は明示bindingの要素列であり、画像extentはImageDim、色・alpha・formatは既存の画像descriptionへ一致させる。schema tagがC#転送recordやnative wire ABIを定義・変更することはない。schema/layout identity、要素型、strideとextentが一致しない転送は準備前に拒否する。

DeviceはImportBuffer/ImportImageまたは同frameの宣言生成経路だけが発行するopaque tokenである。allocation自体は借用し、import時に独立使用権・既知incoming state/contentVersion・identity・範囲を検証して台帳へ保持する。PlanValueはsymbolicなproducer edgeであり、BufferValue/ImageValueからDeviceをCPUへ取り出せない。Stage側のPublishは同authorityでscopeとproducerへ束縛したValueLeaseを発行する。RenderGraphのImageValue/Imageは同じbuilder操作へのfrontend射影であり、別のschema所有者ではない。

SchemaExtent(long,metadata)のmetadataはschema作者が明示する有限のscalarだけとし、任意object IRやpayloadの型消去には使わない。負数、非有限float、最大項目数64・深さ1、文字列各256文字の超過を構築前に拒否し、elementCountとbytesはさらにcompilerの上限へ課金する。画像extentは幅・高さと積をcheckedで検証する。全経路でdefault/foreign/stale tokenを拒否し、Deviceとそれを含むbundleはCPU可読にしない。

### 契約と API 差分

固定基準コミットに対する提案宣言であり、削除行は基準実装の履歴を示す。同じ境界内で相互参照する型と既存抽象への追加メンバーを一度だけ宣言する。

~~~diff
 namespace Lumyte.Graphics.Abstractions
 {
     public interface IShaderArguments
     {
+        // nullは既存raw経路。不変内容のnon-null tokenはcommand-local準備済み経路。
+        object? NativePreparationIdentity => null;
     }
     public interface IGraphicsCommandBuffer
     {
+        void PrepareRender<T>(RenderPassDesc pass, IGraphicsPipeline pipeline,
+            GraphicsRenderStateDesc state, IArgumentTable? table, in T arguments,
+            IndexFormat? indexFormat = null) where T : struct, IShaderArguments;
+        void PrepareCompute<T>(IGraphicsComputePipeline pipeline,
+            IArgumentTable? table, in T arguments) where T : struct, IShaderArguments;
+        void PrepareMesh<T>(RenderPassDesc pass, IMeshPipeline pipeline,
+            GraphicsRenderStateDesc state, IArgumentTable? table, in T arguments)
+            where T : struct, IShaderArguments;
     }

 }
 namespace Lumyte.Graphics.Planning
 {
+    // Graphics assembly所有。Coreにはこれらの型・分類を持ち込まない。
+    public interface ISchema;
+    // 画像のcanonicalなCPU内容と論理画像宣言のschema tag。native wire構造体ではない。
+    public sealed class ImageSchema : ISchema;
+    public readonly record struct ImageDim(uint Width, uint Height);
+    public sealed class SchemaExtent
+    {
+        // metadataは有限のscalar(bool/int/uint/long/ulong/float/double/string)だけをコピー。
+        // 型名・サービス・owner・handle・可変objectをmetadataへ埋め込むことは禁止。
+        public SchemaExtent(long elementCount, IReadOnlyDictionary<string, object> metadata);
+        // elementCount = checked(Width * Height)。幅・高さ0と溢れは拒否。
+        public SchemaExtent(ImageDim dimensions);
+        public long ElementCount { get; }
+        public ImageDim? Dimensions { get; }
+        public IReadOnlyDictionary<string, object> Metadata { get; }
+    }
+    // factory発行の不変CPU snapshot。公開constructorなし、owner/Deviceの内包不可。
+    public sealed class Host<TSchema> where TSchema : ISchema
+    {
+        public SchemaExtent Extent { get; }
+        // 正確なschema/version/element型/stride/countを照合し、内容をコピーする。
+        public static Host<TSchema> Create<TElement>(ReadOnlySpan<TElement> canonical,
+            BufferSchemaBinding<TSchema, TElement> binding, SchemaExtent extent)
+            where TElement : unmanaged;
+    }
+    // 同frameのauthorityだけが発行。公開constructorなし、default/foreign/staleは無効。
+    // native参照やCPU bytes、ownerを公開しない。CPU Readでの取得は禁止。
+    public readonly struct Device<TSchema> where TSchema : ISchema;
+    public static class GraphicsHostValues
+    {
+        // 有効scope・lease・bindingを照合し、canonicalな読取専用snapshotを返す。
+        public static ReadOnlyMemory<TElement> ReadHost<TSchema, TElement>(
+            this StagePreparationContext lifecycle, ValueLease<Host<TSchema>> input,
+            BufferSchemaBinding<TSchema, TElement> binding)
+            where TSchema : ISchema where TElement : unmanaged;
+    }
+    // 以下は直接Pipeline/低水準copy例で使う本ADRの追加API。
+    public sealed record GraphicsStageRequirement(int MaximumPasses,
+        int MaximumResources) : IStageExtensionRequirement;
+    public interface IGraphicsStageContext : IPipelineContext
+    { GraphicsStageCapabilities Graphics { get; } }
+    // 複合能力は作者が明示する。自動union推論は行わない。
+    public interface IGraphicsExecutionContext : IGraphicsStageContext, IExecutionStageContext;
+    // generic ownerからもGraphics能力を供給する。複合contextは作者が別factoryで明示合成する。
+    public class GraphicsContextFactory<TContext, A> : IPipelineContextFactory<IGraphicsStageContext>, IDisposable
+        where TContext : class
+    {
+        public GraphicsContextFactory(GraphicsPipelineBuilder<TContext, A> builder);
+        public IPipelineContextBinding<IGraphicsStageContext> Bind(StagePreparationContext lifecycle);
+        public void Dispose();
+    }
+    public sealed class GraphicsContextFactory : GraphicsContextFactory<IPipelineContext, PipelineUnit>
+    {
+        public GraphicsContextFactory(GraphicsPipelineBuilder builder) : base(builder) { }
+    }
+    public sealed class GraphicsStageCapabilities
+    {
+        // invocation限定。CPU bytesではなく同frameの宣言を読みproducerを登録する。
+        public GraphicsDeclarationScope Plan { get; }
+        // assemblyを跨ぐ公開境界。lifecycle.ReadDeclarationと正確なbinding authorityを使う。
+        // opaque wrapper/metadataを検査するだけでDeviceの画素取得を許さない。
+        public T ReadBundle<T>(StagePreparationContext lifecycle, ValueLease<T> input)
+            where T : IPipelineBundle;
+        // TElementは関連型からでなく、明示binding引数からC#が推論する。
+        // frame/producer/authority/layout/element type/strideを照合。CPU bytesは公開しない。
+        public PlanBuffer<TElement> ReadBuffer<TSchema, TElement>(
+            ValueLease<Device<TSchema>> input, BufferSchemaBinding<TSchema, TElement> binding)
+            where TSchema : ISchema where TElement : unmanaged;
+        // 低水準の非typed宣言入口。主作者例ではReadBufferを使う。
+        public PlanResource Read<TSchema>(ValueLease<Device<TSchema>> input)
+            where TSchema : ISchema;
+        public ValueLease<Device<TSchema>> Publish<TSchema, T>(
+            PlanBuffer<T> resource, SchemaExtent extent)
+            where TSchema : ISchema where T : unmanaged;
+    }
+    public sealed class BufferSchemaBinding<TSchema, TElement>
+        where TSchema : ISchema where TElement : unmanaged
+    {
+        // schema identity/version、buffer layout、element typeとstrideを固定して検証。
+        public BufferSchemaBinding(string schemaIdentity, uint schemaVersion, uint elementStride);
+    }
+    public readonly record struct PlanRange(ulong Offset, ulong Count);
+    public abstract class PlanResource { public PlanRange Range { get; } }
+    public sealed class PlanBuffer<T> : PlanResource where T : unmanaged;
+    public sealed class GraphicsPlanBuilder
+    {
+        internal GraphicsPlanBuilder(); // session由来builderの非所有viewだけ。
+        // canonical typed root登録。Hostもopaque bundleも同runへadmitする。
+        // schema/有限extent・全opaque子を検証、保持量を予約してからcaptureする。
+        // HostはCPU内容への独立使用権を台帳で保持。外部ValueLeaseは受け入れない。
+        public PlanValue<T> Input<T>(T input);
+        // Coreの閉じたprogramを公開visitor経由で同frameへ射影。実評価はしない。
+        internal PlanValue<O> DeclareCompiled<TContext, A, O>(
+            PipelineProgram<TContext, A, O> program,
+            IPipelineContextFactory<TContext> contexts, PlanValue<A> input) where TContext : class;
+        public PlanValue<O> DeferCpu<TContext, A, O>(
+            IStageFactory<TContext, A, O> factory, CompiledStageDescription compiled,
+            IPipelineContextFactory<TContext> contexts, PlanValue<A> a) where TContext : class;
+        public PlanValue<O> DeferCpu<TContext, A, B, O>(
+            IStageFactory<TContext, A, B, O> factory, CompiledStageDescription compiled,
+            IPipelineContextFactory<TContext> contexts, PlanValue<A> a, PlanValue<B> b) where TContext : class;
+        public PlanValue<O> DeferCpu<TContext, A, B, C, O>(
+            IStageFactory<TContext, A, B, C, O> factory, CompiledStageDescription compiled,
+            IPipelineContextFactory<TContext> contexts, PlanValue<A> a, PlanValue<B> b, PlanValue<C> c) where TContext : class;
+        public PlanValue<O> DeferCpu<TContext, A, B, C, D, O>(
+            IStageFactory<TContext, A, B, C, D, O> factory, CompiledStageDescription compiled,
+            IPipelineContextFactory<TContext> contexts, PlanValue<A> a, PlanValue<B> b, PlanValue<C> c, PlanValue<D> d) where TContext : class;
+        public PlanValue<O> DeferCpu<TContext, A, B, C, D, E, O>(
+            IStageFactory<TContext, A, B, C, D, E, O> factory, CompiledStageDescription compiled,
+            IPipelineContextFactory<TContext> contexts, PlanValue<A> a, PlanValue<B> b, PlanValue<C> c, PlanValue<D> d, PlanValue<E> e) where TContext : class;
+        public PlanValue<O> DeferCpu<TContext, A, B, C, D, E, F, O>(
+            IStageFactory<TContext, A, B, C, D, E, F, O> factory, CompiledStageDescription compiled,
+            IPipelineContextFactory<TContext> contexts, PlanValue<A> a, PlanValue<B> b, PlanValue<C> c, PlanValue<D> d, PlanValue<E> e, PlanValue<F> f) where TContext : class;
+        // 入力使用権だけを保持。成功時に同frameのopaque tokenを発行し、失敗時はcaller所有。
+        public Device<TSchema> ImportBuffer<TSchema, TElement>(IGraphicsBuffer<TElement> buffer,
+            IDisposable independentUse, BufferSchemaBinding<TSchema, TElement> binding,
+            SchemaExtent extent, InteropState incoming, ulong contentVersion)
+            where TSchema : ISchema where TElement : unmanaged;
+        public Device<ImageSchema> ImportImage(IGraphicsTextureView view, IDisposable independentUse,
+            ImageDescription description, InteropState incoming, ulong contentVersion);
+        // 同frameのproducer・versionを保持してsymbolic値と画像宣言を相互射影する。
+        public PlanValue<Device<ImageSchema>> ImageValue(PlanImage image);
+        public PlanImage Image(PlanValue<Device<ImageSchema>> value);
+        // symbolic Device edgeの型/schema/extentを検証して宣言へ射影。bytesは読まない。
+        public PlanBuffer<T> Buffer<TSchema, T>(PlanValue<Device<TSchema>> value)
+            where TSchema : ISchema where T : unmanaged;
+        // 同scopeの宣言をsymbolic Device出力へ包み、producerとextentを継承する。
+        public PlanValue<Device<TSchema>> BufferValue<TSchema, T>(
+            PlanBuffer<T> resource, SchemaExtent extent) where TSchema : ISchema where T : unmanaged;
+        // symbolic producerのroot宣言だけ。実値/独立export leaseを公開しない。
+        public void Export<T>(PlanValue<T> output);
+        public PlanBuffer<T> CreateBuffer<T>(BufferDesc<T> description) where T : unmanaged;
+        public PlanPass AddPass(string name);
+        public PlanResource Resource<TSchema>(Device<TSchema> value) where TSchema : ISchema;
+        public void Export(PlanResource resource);
+        public void Export(PlanResource resource, BarrierScope finalScope);
+    }
+    // 1回のDeclareCompiled専用。Core programとbuilderの所属へ束縛する。
+    internal sealed class GraphicsEdgeMap<TContext, A, O> where TContext : class
+    {
+        internal GraphicsEdgeMap(PipelineProgram<TContext, A, O> program,
+            GraphicsPlanBuilder builder, PlanValue<A> root);
+        public PlanValue<T> Get<T>(PipelineEdge<T> edge);
+        public void Add<T>(PipelineEdge<T> edge, PlanValue<T> value);
+    }
+    public sealed class GraphicsDeclarationScope
+    {
+        // 操作前にpass/resource数を予約。scope失効・超過・宣言失敗を拒否する。
+        public PlanBuffer<T> CreateBuffer<T>(BufferDesc<T> description) where T : unmanaged;
+        public GraphicsPassScope AddPass(string name);
+    }
+    public sealed class PlanPass
+    {
+        public void Read(PlanResource resource, PlanRange range,
+            BarrierScope scope, TextureState? textureState = null);
+        public PlanBuffer<T> Write<T>(PlanBuffer<T> input, PlanRange range,
+            PlanWriteMode mode, BarrierScope scope) where T : unmanaged;
+    }
+    public sealed class GraphicsPassScope
+    {
+        // 同じ宣言をinvocationの制限viewとして行い、失効後の追加を拒否する。
+        public void Read(PlanResource resource, PlanRange range,
+            BarrierScope access, TextureState? state = null);
+        public PlanBuffer<T> Write<T>(PlanBuffer<T> input, PlanRange range,
+            PlanWriteMode mode, BarrierScope access) where T : unmanaged;
+        public void Copy<T>(PlanBuffer<T> source, PlanRange sourceRange,
+            PlanBuffer<T> destination, PlanRange destinationRange) where T : unmanaged;
+    }
+    public static class StructuredPlanCommands
+    {
+        public static void Copy<T>(this PlanPass pass, PlanBuffer<T> source,
+            PlanRange sourceRange, PlanBuffer<T> destination, PlanRange destinationRange)
+            where T : unmanaged;
+    }
+    // いずれも不変descriptor/所有scopeへ結び付き、利用者がnative参照を捏造しない。
+    public sealed class PlanImage;
+    // 同frame/runのsymbolic edge。実値を読むValue/await APIを持たない。
+    public sealed class PlanValue<T>;
+    public sealed class ResourceVersion<T>;
+    public sealed class PlanSampledImage;
+    public sealed class PlanSampler;
+    public sealed class ArgumentField<TArguments, TField>;
+    public sealed class ArgumentRecipe<TArguments> where TArguments : struct
+    {
+        public ArgumentRecipe<TArguments> Bind<TField>(ArgumentField<TArguments, TField> field, TField reference);
+        public ArgumentRecipe<TArguments> Set<T>(ArgumentField<TArguments, T> field, T constant) where T : unmanaged;
+        // 全到達先・最大要素・索引範囲を事前宣言し、集合外を拒否する。
+        public ArgumentRecipe<TArguments> BindArray<T>(ArgumentField<TArguments, PlanResourceArray<T>> field,
+            PlanResourceArray<T> references, int maximumCount, IndexRange reachable);
+    }
+    public sealed class RasterPlanPass<TArguments> where TArguments : struct
+    {
+        public PlanSampledImage Sample(PlanImage image);
+        public PlanSampler Sampler(SamplerHandle sampler);
+        public ArgumentRecipe<TArguments> Arguments();
+        public PlanImage ColorOutput(ImageDescription description, AttachmentLoadOp load);
+        public void Draw(ArgumentRecipe<TArguments> arguments, uint vertexCount);
+    }
+    // 新しい作者向けplanning契約。contextだけ反変、多入力factoryにも同形を設ける。
+    // factory自身をVisitから受け取り、既知Stage型switchや不透明Runへ変換しない。
+    public interface IGraphicsStagePlanningFactory<in TContext, A, O> :
+        IStageFactory<TContext, A, O> where TContext : class
+    {
+        // 不変captureとsymbolic入力から有限recipeを登録。実Host読出し/Submit/await不可。
+        // contextsは評価時のtyped binding用に保持するだけ。ここでprocessorを評価しない。
+        PlanValue<O> Declare(GraphicsPlanBuilder builder,
+            IPipelineContextFactory<TContext> contexts, PlanValue<A> input);
+    }
+    public interface IGraphicsStagePlanningFactory<in TContext, A, B, O> :
+        IStageFactory<TContext, A, B, O> where TContext : class
+    {
+        PlanValue<O> Declare(GraphicsPlanBuilder builder, IPipelineContextFactory<TContext> contexts,
+            PlanValue<A> a, PlanValue<B> b);
+    }
+    public interface IGraphicsStagePlanningFactory<in TContext, A, B, C, O> :
+        IStageFactory<TContext, A, B, C, O> where TContext : class
+    {
+        PlanValue<O> Declare(GraphicsPlanBuilder builder, IPipelineContextFactory<TContext> contexts,
+            PlanValue<A> a, PlanValue<B> b, PlanValue<C> c);
+    }
+    public interface IGraphicsStagePlanningFactory<in TContext, A, B, C, D, O> :
+        IStageFactory<TContext, A, B, C, D, O> where TContext : class
+    {
+        PlanValue<O> Declare(GraphicsPlanBuilder builder, IPipelineContextFactory<TContext> contexts,
+            PlanValue<A> a, PlanValue<B> b, PlanValue<C> c, PlanValue<D> d);
+    }
+    public interface IGraphicsStagePlanningFactory<in TContext, A, B, C, D, E, O> :
+        IStageFactory<TContext, A, B, C, D, E, O> where TContext : class
+    {
+        PlanValue<O> Declare(GraphicsPlanBuilder builder, IPipelineContextFactory<TContext> contexts,
+            PlanValue<A> a, PlanValue<B> b, PlanValue<C> c, PlanValue<D> d, PlanValue<E> e);
+    }
+    public interface IGraphicsStagePlanningFactory<in TContext, A, B, C, D, E, F, O> :
+        IStageFactory<TContext, A, B, C, D, E, F, O> where TContext : class
+    {
+        PlanValue<O> Declare(GraphicsPlanBuilder builder, IPipelineContextFactory<TContext> contexts,
+            PlanValue<A> a, PlanValue<B> b, PlanValue<C> c, PlanValue<D> d, PlanValue<E> e, PlanValue<F> f);
+    }
+    public interface IGraphicsPlanSource<TContext, A, O> where TContext : class
+    {
+        // 全typed DAGとdeferred CPU評価を同scopeへ同期登録し、symbolic出力を返す。
+        // GPU recipeを先に固定し、effectの実Lowerは解析後。GPU await/実Host読出しなし。
+        PlanValue<O> Declare(GraphicsPlanBuilder builder, IPipelineContextFactory<TContext> contexts, PlanValue<A> input);
+    }
 }
~~~

~~~diff
 namespace Lumyte.Graphics.Planning
 {
+    // アプリがExecutionRuntimeへ登録し、Host配置なら同じthreadからphaseをpumpする。
+    public sealed class GraphicsExecutionModule : IExecutionModule
+    {
+        public PhaseKey HostPhase { get; }
+        // 固定ownerへの公開配送。async delegateを受けずaction内await不可。
+        // cleanupは停止中も配送可能。handler内再入pumpは禁止。
+        public ValueTask InvokeAsync(Action action, bool cleanup = false);
+    }
+    public sealed class GraphicsDeviceSession : IDisposable
+    {
+        // graphicsOwnerは既存ExecutionRuntimeへ登録済みの固定owner。runtime自体は借用する。
+        public GraphicsDeviceSession(GraphicsExecutionModule execution, IGraphicDevice device,
+            GraphicsPlanningBudget? budget = null);
+        public GraphicsPipelineBuilder CreateBuilder(PipelineBudget pipelineBudget,
+            PipelineValueDescription unitDescription);
+        public GraphicsPipelineBuilder<TContext, A> CreateBuilder<TContext, A>(
+            PipelineBudget pipelineBudget, PipelineValueDescription inputDescription) where TContext : class;
+        public GraphicsSubmissionBatch CreateSubmissionBatch(int maximumSegments);
+        // 登録済batch/部分prepareもGPU側をdrain。surface未releaseのpinは残し、
+        // hostの明示release確認後にRetireを再試行する。surfaceを暗黙Presentしない。
+        public ValueTask RecoverAsync(GraphicsDeviceRetirementProof proof);
+        public ValueTask DrainAsync();
+        public ValueTask RetireAsync();
+        // 使用中/隔離中は拒否。暗黙wait/device破壊はしない。
+        public void Dispose();
+    }
+    // sessionだけが生成。公開compiled戻り値は常にCore抽象基底。
+    public class GraphicsPipelineBuilder<TContext, A> : PipelineBuilder<TContext, A> where TContext : class
+    {
+        internal GraphicsPipelineBuilder(GraphicsDeviceSession session, PipelineBudget budget,
+            PipelineValueDescription inputDescription) : base(budget, inputDescription) { }
+        // 非所有の宣言view。同じidentity・予算・freezeを使い、独立Compileを持たない。
+        public GraphicsPlanBuilder Plan { get; }
+        public GraphicsImageExportReservation ReserveImageExport(PlanImage output);
+        protected override CompiledPipelinePlan<TContext, A, O> CompileCore<O>(
+            PipelineProgram<TContext, A, O> program);
+        protected override ValueTask<CompiledPipelinePlan<TContext, A, O>> CompileCoreAsync<O>(
+            PipelineProgram<TContext, A, O> program, CancellationToken cancellationToken);
+        protected override void DisposeUncompiledCore();
+        protected override ValueTask RetireUncompiledCoreAsync();
+    }
+    public sealed class GraphicsPipelineBuilder : GraphicsPipelineBuilder<IPipelineContext, PipelineUnit>
+    {
+        internal GraphicsPipelineBuilder(GraphicsDeviceSession session, PipelineBudget budget,
+            PipelineValueDescription inputDescription) : base(session, budget, inputDescription) { }
+        // 閉じた直接宣言をUnit programへまとめ、同じcompile一回権を消費。
+        public CompiledPipelinePlan<IPipelineContext, PipelineUnit, PipelineUnit> Compile();
+        public ValueTask<CompiledPipelinePlan<IPipelineContext, PipelineUnit, PipelineUnit>> CompileAsync(
+            CancellationToken cancellationToken = default);
+    }
+    // builderがCompile前に発行。成功時はcompiled ledgerへ移管。
+    // default/foreign/stale・Compile開始以後の予約追加を拒否。
+    public sealed class GraphicsImageExportReservation : IDisposable
+    {
+        // 全producer成功・GPU完了・command退役後だけ。通常/高度経路の共通公開条件。
+        public GraphicsExportedImage Value { get; }
+        public GraphicsImageExportUseLease AcquireUse();
+        public ValueTask RetireAsync(); // 独立useは維持、失敗時は台帳に保持して再試行。
+        public void Dispose(); // 固定owner上だけ。未完了/隔離中の強制解放は拒否。
+    }
+    internal sealed class PreparedGraphicsExecution : IDisposable
+    {
+        // 内部backendの予約owner接続。公開pipeline flowには露出しない。
+        // 最終epoch未materializeでも予約とownerをpin。SubmitもValue公開もしない。
+        public GraphicsImageExportLease AcquireImageExport(GraphicsImageExportReservation reservation);
+        public void Dispose(); // 実行中は拒否。退役時もexport/use保持資源を解放しない。
+    }
+    public sealed record GraphicsExportedImage
+    {
+        // 借用view。DescriptionとOutgoingState/versionは同じ最終内容に束縛。
+        public IGraphicsTextureView View { get; }
+        public ImageDescription Description { get; }
+        public GraphicsAllocationIdentity Identity { get; }
+        public InteropSubresources Range { get; }
+        public InteropState OutgoingState { get; }
+        public ulong ContentVersion { get; }
+    }
+    public sealed class GraphicsImageExportLease
+    {
+        // 全最終producer成功・GPU完了・必要command退役後だけ。未完了/失敗時は拒否。
+        public GraphicsExportedImage Value { get; }
+        // 未返却leaseの公開済内容だけ。有限予算を予約して独立pinする。
+        // 元lease返却後もuseが生存し、実allocationは共通ledgerで一回だけ課金。
+        public GraphicsImageExportUseLease AcquireUse();
+        public ValueTask RetireAsync(); // 固定ownerへ配送。成功済返却は反復しない。
+    }
+    public sealed class GraphicsImageExportUseLease : IDisposable
+    {
+        public GraphicsExportedImage Value { get; }
+        public ValueTask RetireAsync();
+        public void Dispose(); // 固定owner上だけ。batch移管後は呼出し側から返さない。
+    }
+    internal sealed class GraphicsExecution : IDisposable
+    {
+        // 一回claimしたpreparedで全epochを順次Prepare/Record/Submit/Waitする。
+        // 成功時は必要commandを退役し、export/useが保持するownerは残す。
+        // 取消しでも受理済仕事とownerはsessionに残る。
+        public ValueTask ExecuteAsync(CancellationToken cancellationToken);
+        public ValueTask RetireAsync();
+        public GraphicsRecoveryState Recovery { get; }
+        public void Recover(GraphicsDeviceRetirementProof proof);
+        public void Dispose();
+    }
 }
~~~

~~~diff
 namespace Lumyte.Graphics.Abstractions
 {
+    // 同device世代の同allocationは型付き別名を含め同じ値。defaultは無効。
+    public readonly struct GraphicsAllocationIdentity;
+    public interface IGraphicsResourceIdentitySource
+    {
+        public GraphicsAllocationIdentity AllocationIdentity { get; }
+    }
-    public interface IGraphicsTexture : IDisposable
+    public interface IGraphicsTexture : IDisposable, IGraphicsResourceIdentitySource
     { /* 既存メンバーは維持。viewはTextureのidentityとInfoのrangeを使う。 */ }
-    public interface IGraphicsBuffer<T> : IDisposable where T : unmanaged
+    public interface IGraphicsBuffer<T> : IDisposable, IGraphicsResourceIdentitySource where T : unmanaged
     { /* 既存メンバーは維持。 */ }
-    public interface IGraphicsShaderDataBuffer<T> : IDisposable where T : struct, IShaderArguments
+    public interface IGraphicsShaderDataBuffer<T> : IDisposable, IGraphicsResourceIdentitySource
+        where T : struct, IShaderArguments
     {
+        // 既存メンバーは維持。同allocation wrapperは同identityを公開。
+        // 元bufferの型を保つ。static wire契約不一致は書込前に拒否する。
+        // sourceは同期的に消費し、mapped Upload以外を拒否。未対応実装は明示失敗。
+        void CopyFrom<TSource>(ReadOnlySpan<TSource> source, ulong elementOffset = 0)
+            where TSource : struct, IShaderArguments;
     }
+    public readonly record struct SurfaceImageEntryState(TextureState Layout,
+        BarrierScope Access, bool Initialized, ulong ContentVersion);
     public interface IGraphicsSurfaceFrame : IDisposable
     {
+        // 取得成功時の実状態。acquire同期を不要にする値ではない。
+        // 初回Undefined/再利用Presentをbackendが区別。未知状態ではinteropを拒否。
+        public SurfaceImageEntryState EntryState { get; }
     }
 }
 namespace Lumyte.Graphics.Planning
 {
+    public readonly record struct InteropState(BarrierScope Access,
+        TextureState? Layout, bool Initialized);
+    // buffer byte range、texture aspect/mip/layerを区別する有限範囲。
+    public readonly struct InteropSubresources;
+    public abstract class InteropResourceLease
+    {
+        public GraphicsAllocationIdentity Identity { get; }
+        public InteropSubresources Range { get; }
+        public InteropState InitialState { get; }
+        public InteropResourceVersion InitialVersion { get; }
+    }
+    public sealed class InteropImageLease : InteropResourceLease
+    {
+        // 借用view。raw作者はこれを使い実command-local準備を行える。
+        public IGraphicsTextureView View { get; }
+        public new InteropImageVersion InitialVersion { get; }
+    }
+    public sealed class InteropBufferLease<T> : InteropResourceLease where T : unmanaged
+    {
+        public new InteropBufferVersion<T> InitialVersion { get; }
+        public uint ElementStride { get; }
+    }
+    public sealed class InteropBufferVersion<T> : InteropResourceVersion where T : unmanaged
+    { public new InteropBufferLease<T> Resource { get; } }
+    // 未完了producer依存を含む宣言handle。CPU内容やallocation ownerではない。
+    public abstract class InteropResourceVersion
+    {
+        public InteropResourceLease Resource { get; }
+    }
+    public sealed class InteropImageVersion : InteropResourceVersion
+    { public new InteropImageLease Resource { get; } }
+    public enum InteropAccess { Read, WriteDiscard, ReadWrite }
+    // writeはAddDirect時に後継versionを生成。ReadWriteはinitialized入力必須。
+    public sealed record DirectResourceUse(InteropResourceVersion Input,
+        InteropSubresources Range, InteropAccess Access,
+        InteropState Entry, InteropState Exit);
+    public sealed record DirectSegmentSource
+    {
+        // 未記録・同device。AddDirect成功時に実command所有権を一回移管。
+        public required IGraphicsCommandBuffer Commands { get; init; }
+        public required IReadOnlyList<DirectResourceUse> Uses { get; init; }
+        // 不変・有限。推移参照/whole-table等の物理closureも含む。
+        public required IReadOnlyList<InteropResourceLease> ResourceClosure { get; init; }
+        // 独立使用lease/準備ownerだけを移管。allocation自体は借用。
+        public required IReadOnlyList<IDisposable> UseOwners { get; init; }
+        // 上記実commandへ同期記録。Finishはbatchが行う。完全申告は作者契約。
+        // 未申告参照、allocation/table追加、Submitは禁止。
+        public required Action<IGraphicsCommandBuffer> Record { get; init; }
+    }
+    // batchが発行。default/foreign/staleを拒否。
+    public readonly struct DirectSegmentHandle;
+    public sealed class PreparedSubmissionSegment
+    {
+        public IReadOnlyList<IGraphicsCommandBuffer> CommandBuffers { get; }
+        public SubmissionOwnershipTicket Ownership { get; }
+    }
+    // 実command集合/世代/epoch/producerへ束縛された回収entry。独立Dispose不可。
+    public sealed class SubmissionOwnershipTicket;
+    // 構築不可。実IGraphicsSubmissionはbatchだけが所有する借用view。
+    public sealed class GraphicsSubmissionReceipt
+    {
+        public IReadOnlyList<SubmissionOwnershipTicket> ExpectedCoverage { get; }
+        public IReadOnlyList<IGraphicsCommandBuffer> ActualCommands { get; }
+    }
+    public enum GraphicsBatchSubmissionState { NotAttempted, AcceptanceUnknown, KnownSubmitted, GpuComplete, Recovered }
+    public sealed record GraphicsBatchRecoverySnapshot(
+        GraphicsBatchSubmissionState Submission, bool SurfacePinsOutstanding, bool CleanupPending);
+    public sealed class GraphicsSubmissionBatch
+    {
+        // 固定owner上で実初期state/access/identityをbackendから取得。
+        // turn寿命表示は入場前に拒否。
+        // 元surfaceはhost所有。使用lease返却はsurface releaseではない。
+        // hostのsurface pinをrelease確認まで残し、session drainだけでは返さない。
+        // 登録/pinの公開は成功時だけ。失敗時はsurface未登録のままで、
+        // 内部の部分ownerだけをsessionが回収する。hostは元surfaceを保持する。
+        public InteropImageLease AcquireSurfaceImage(IGraphicsSurfaceFrame surface);
+        // 使用権を一回移管しbackend identityへ正規化。既知incoming状態必須。
+        // export useではValueのview/description/state/versionとの一致も検証。
+        public InteropImageLease AcquireImage(IGraphicsTextureView view,
+            IDisposable independentUseLease, ImageDescription description,
+            InteropState incoming, ulong contentVersion);
+        // use.Valueのview/description/state/version/identity/rangeをそのまま継承。
+        // 検証成功時だけ使用権を移管。失敗時はcallerがuseを保持。
+        public InteropImageLease AcquireImage(GraphicsImageExportUseLease use);
+        public InteropBufferLease<T> AcquireBuffer<T>(IGraphicsBuffer<T> buffer,
+            IDisposable independentUseLease, InteropSubresources range,
+            InteropState incoming, ulong contentVersion) where T : unmanaged;
+        public DirectSegmentHandle AddDirect(DirectSegmentSource source);
+        public InteropImageVersion Output(DirectSegmentHandle segment, InteropImageLease image);
+        // 同batch/世代・physical identity/subrange/element type/stride/version、writerとcoverageを照合。
+        // read-only segment、foreign/stale output、未宣言/未初期化範囲はRecord前に拒否。
+        public InteropBufferVersion<T> Output<T>(DirectSegmentHandle segment,
+            InteropBufferLease<T> buffer) where T : unmanaged;
+        // 宣言済frameのoutputを同batchの未完了producerとして公開。
+        public InteropImageVersion AddBuilder(GraphicsPipelineBuilder frame, PlanImage output);
+        // 同一取得imageの最終versionだけ。Present状態へのbarrier/rootを追加。
+        public void ExportForPresent(InteropImageVersion output);
+        public void Own(IDisposable useOwner);
+        // 最初のawait前に全frameをatomic claim/freeze。単一epochだけ。
+        // 全manifest→共通compile→境界barrier。Submit/Presentなし。
+        public ValueTask<CompiledPipelinePlan<IPipelineContext, PipelineUnit, PipelineUnit>> CompileAsync(
+            CancellationToken cancellationToken = default);
+        // raw明示経路の実record入口。CompileAsyncと排他で一回だけclaimする。
+        // 全体compile/barrierと全segmentの既知native準備に続き、structured segmentの
+        // Prepare/Record/Finishを完了する。direct segmentはRecordDirectAsyncで一回記録する。
+        // 単一queue/epoch・値確定済recipe限定。CPU Stage評価、Submit/Present/GPU waitなし。
+        // 未評価CPU値/GPU完了待ちが必要なら実効果前に拒否。通常common-plan Executeを使う。
+        public ValueTask SealAsync(CancellationToken cancellationToken = default);
+        // Seal成功後だけ。全command-local準備済closureを一回record/Finish。再準備/二回record拒否。
+        public ValueTask<PreparedSubmissionSegment> RecordDirectAsync(
+            DirectSegmentHandle segment, CancellationToken cancellationToken = default);
+        // 全segment ready後だけ公開。bridgeを含み順序と実command identityを固定。
+        public IReadOnlyList<IGraphicsCommandBuffer> CommandBuffers { get; }
+        public PipelineStage AcquireWaitStages { get; }
+        // 固定owner。全ticketを先に隔離→実Queue.Submit一回→receipt一回attach。
+        // exact commands/coverage/waits/signalsを検証。再Submit禁止。
+        public GraphicsSubmissionReceipt Submit(QueueSubmitDesc description);
+        // 取消しは待機だけ。surface releaseを含まない。
+        public ValueTask WaitForCompletionAsync(CancellationToken cancellationToken = default);
+        // hostが明示呼出し。登録済surfaceだけに既存WaitForReleaseAsyncを配送し、
+        // 完了を記録してsurface pinを返す。Submit/Present/GPU waitはしない。
+        // 取消し時はpinを維持。未送信acquireのreleaseにも同じ境界を使う。
+        public ValueTask WaitForSurfaceReleaseAsync(IGraphicsSurfaceFrame surface,
+            CancellationToken cancellationToken = default);
+        // 診断用snapshot。判定と回収の正本はbatch内台帳。
+        public GraphicsBatchRecoverySnapshot RecoveryState { get; }
+        // 全開始taskをdrain。未試行ならAbort、既知receiptなら実完了を待つ。
+        // unknownは証明なしで拒否。surface pin/native releaseは別操作で残す。
+        // 成功済cleanupをskipし、失敗時も同じowner集合から再試行できる。
+        public ValueTask DrainOrAbortAsync(CancellationToken cancellationToken = default);
+        // 未送信仕事だけ。開始済prepareを全drainしてcommand-first回収。
+        public ValueTask AbortAsync();
+        // GPU完了と必要surface pin返却後、またはAbortの回収再試行。
+        // 使用中/受理不明は拒否。独立exportが残るownerも保持。
+        public ValueTask RetireAsync();
+        // 同device世代のGPU側回収だけ。surface pinは別のrelease確認まで残す。
+        public ValueTask RecoverAsync(GraphicsDeviceRetirementProof proof);
+    }
 }
~~~

~~~diff
 namespace Lumyte.Graphics.Planning
 {
+    // Graphics assembly内部。公開APIはCore基底のみを返す。
+    internal sealed class CompiledGraphicsPlan<TContext, A, O> :
+        CompiledPipelinePlan<TContext, A, O> where TContext : class
+    {
+        // Coreが検証したmetadataを実際に基底へ渡す。closed frame用constructorも同じprogramを渡す。
+        internal CompiledGraphicsPlan(PipelineProgram<TContext, A, O> program,
+            PipelineBudget budget) : base(program, budget, PipelineReusePolicy.SingleUse) { }
+        // runはCore発行。GPU stateはtyped prepared派生へ保持し、共通object袋を持たない。
+        protected override ValueTask<PreparedPipelineRun<O>> PrepareCoreAsync(
+            PipelineRunContext<TContext, A, O> run, CancellationToken cancellationToken);
+        protected override ValueTask<PipelineResult<O>> ExecuteCoreAsync(
+            PipelineRunContext<TContext, A, O> run, PreparedPipelineRun<O> preparedRun,
+            CancellationToken cancellationToken);
+        protected override ValueTask RetireCoreAsync();
+    }

 }
~~~

~~~diff
 namespace Lumyte.Graphics.Planning
 {
+    public static class GraphicsPipelineDeclarationExtensions
+    {
+        // atomic pinを取得したimport programをbuilder台帳へ登録し、private pinned payloadからfresh slot mapへlowerする。挿入rootのschema/版/layout/有限上限を照合しDescribeを繰り返さない。実評価しない。
+        public static PlanValue<O> Declare<TContext, A, O>(
+            this IPipelineTemplate<TContext, A, O> template, GraphicsPlanBuilder builder,
+            IPipelineContextFactory<TContext> contexts, PlanValue<A> input) where TContext : class;
+    }

 }
~~~

## 検討した代替案

- 型を機能別の本文に分散する: 短い一覧になるが、context factoryとframe、frameとcompile結果・batchの相互参照を切れない。宣言を変えず一つの境界契約にする。

## 結果と影響

作者は共通の公開境界を先に確認できる。実行・binding・送信の算法、所有権の状態遷移と利用例は各機能の判断として分離し、公開宣言を複製しない。

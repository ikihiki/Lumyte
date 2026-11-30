# ADR-GRAPHICS-0050: GPU資源・引数bindingと記録前準備を一つの計画で解決する

- 状態: 採用
- 日付: 2026-11-30
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`
- 変更関係: 一部変更
- 変更元: [GRAPHICS-0032](GRAPHICS-0032-drawing2d-shared-argument-tables.md#決定)と[GRAPHICS-0035](GRAPHICS-0035-csharp-authoritative-shader-transfer.md#決定)の準備と登録所有。
- 変更対象: 共通資源versionとbinding計画、epoch Prepareへ集約する。
- 継続する判断: C#転送配置・wire ABI・whole-table binding・明示送信。

## 背景

GPU処理の作者は、入口ごとに別々の資源配置とtable準備を行うと、別名・旧内容・物理bindingの保持期間を照合できない。基準コミットのsrc/Graphics/Lumyte.Graphics.Drawing2D/Execution/DrawingArgumentPlan2D.csとsrc/Graphics/Lumyte.Graphics.RenderGraph/GraphShaderResourceOwner.csでは準備が分かれている。

## 決定

全入口を資源version・使用範囲・有限recipeへ展開し、共通compilerが配置とbindingを決める。native資源・table・payload・PSOをPrepareで確定し、Recordは準備済み仕事だけを記録する。

### 利用者の変更前・変更後

変更前は基準コミットのRenderGraph.CreateBuffer/AddPassで資源と記録callbackを作り、個別ownerが準備する。変更後は同じcopy処理をsymbolic資源versionと明示useへ展開する。copyは内容変換ではなく同じ4要素の転送であり、型付きStageの記述と同frameへの展開は次のとおりである。

~~~csharp
using Lumyte.Graphics.RenderGraph;

// 変更前：基準RenderGraphへcopy callbackを宣言する。
// graph、source/destinationのtyped sliceと使用宣言はアプリが構築済み。
graph.AddPass("copy", context => context.Commands.CopyBuffer(source, destination));
// context.Commandsは基準RenderGraphContextの実command。使用宣言と保持は別途管理する。
~~~

### Pipelineを直接書いた場合の変換

Stage/ThenとInvokeで作った型付きDAGを同じframeへ登録し、GPU recipeの事前宣言と入力ready後のCPU評価を分ける。

- **定義の保存**: Completeはfactoryと不変パラメーター、型付きedge、schema/extent、producer依存を固定する。
- **templateの挿入**: Invokeは同じgraphへnodeを複製しproducerを付け直す。別pipelineを一nodeとして実行し、結果leaseだけを渡す方式ではない。
- **hostの仕事**: PipelineBuildHostがfactoryを検証・生成し、GraphicsContextFactoryが同frameへ束縛した型付きサービスを呼出しごとに貸す。別のDefine/Compileを実行しない。
- **宣言と実行**: GraphicsPipelineTemplate.Declareは全typed DAG、deferred CPU評価node、GPUの有限recipeと転送依存を同じframeへ登録し、実値でないPlanValueを返す。GPU完了をawaitせず、Hostの実内容を要求しない。frame.ExecuteAsyncが初期CPU評価、全体compile、区間のnative準備、記録・送信・実完了待機と後段CPU評価を進める。CoreのIPipeline.PrepareAsyncはCPUだけのeager評価、またはGPU完了依存のないeager宣言に限定し、混合経路をprocessor開始前のBuild/admissionで拒否する。compiled.PrepareAsyncはnative準備、IStageProcessor.PrepareAsyncは入力がdata-readyになった時の評価であり、全構造の登録操作ではない。

sessionとGraphicsExecutionModuleはloop外で構築・開始済みとし、固定owner phaseのpumpを続ける。frameはsession.CreateFrameで取得し、pipelineBudgetはMaxInputElementsを含む有限Core予算である。入力の同frame所属と独立使用leaseを登録してから宣言する。

次はRenderGraphを使わず、copy部品を二回同じframeへ展開する利用例である。

~~~csharp
using Lumyte.Pipelines;
using Lumyte.Graphics.Planning;

var t = new PipelineGraph<IGraphicsStageContext, Device<IntSchema>>();
var definition = t.Complete(t.Input.Then(new CopyStage()));
var g = new PipelineGraph<IGraphicsStageContext, Device<IntSchema>>();
var first = g.Invoke(definition, g.Input);
var expanded = g.Complete(g.Invoke(definition, first));

using var template = session.Build(expanded, pipelineBudget);
var contexts = new GraphicsContextFactory(frame);
// inputはframeに属する4要素bufferのDevice<IntSchema>宣言。
PlanValue<Device<IntSchema>> root = frame.Plan.Input(input);
PlanValue<Device<IntSchema>> result = template.Declare(frame.Plan, contexts, root);
frame.Plan.Export(result); // producerをroot化する宣言。実値/独立使用leaseは取得しない。

await frame.ExecuteAsync(ct);
contexts.Dispose(); // 失敗時はbindingと共にdrain/回収まで保持する。
// 正常完了後は次のframeを取得できる。失敗時はsessionの回収契約へ進む。
~~~

CopyStageのfactoryはIGraphicsStagePlanningFactoryも実装し、次のcopy recipeをsymbolic入力から事前宣言する。以下はGPU完了依存がないeager経路用processorの抜粋であり、session.Buildはこれを実行して構造を推測しない。混合経路のplanning実装も同じsource/read、新storage/write、copyと出力versionを宣言する。

~~~csharp
using Lumyte.Pipelines;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Planning;

sealed class CopyStage : IStage<IGraphicsStageContext, Device<IntSchema>, Device<IntSchema>>,
    IGraphicsStagePlanningFactory<IGraphicsStageContext, Device<IntSchema>, Device<IntSchema>>
{
    public IStageFactory<IGraphicsStageContext, Device<IntSchema>, Device<IntSchema>> Factory => this;
    public StageRequirements Describe(StageInputDescriptions inputs)
        => new(4096, [new GraphicsStageRequirement(1, 1)])
            { OutputMaxElements = 4 };
    public IStageProcessor<IGraphicsStageContext, Device<IntSchema>, Device<IntSchema>>
        Create(StageBuildContext context) => new Processor();

    public PlanValue<Device<IntSchema>> Declare(GraphicsPlanBuilder builder,
        IPipelineContextFactory<IGraphicsStageContext> contexts,
        PlanValue<Device<IntSchema>> input)
    {
        PlanBuffer<int> source = builder.Buffer<IntSchema, int>(input);
        var storage = builder.CreateBuffer<int>(new()
        { Count = 4, Usage = BufferUsage.CopySource | BufferUsage.CopyDestination });
        var pass = builder.AddPass("copy");
        pass.Read(source, source.Range, new(PipelineStage.Copy, ResourceAccess.CopyRead));
        var output = pass.Write(storage, storage.Range, PlanWriteMode.Discard,
            new(PipelineStage.Copy, ResourceAccess.CopyWrite));
        pass.Copy(source, source.Range, output, output.Range);
        return builder.BufferValue<IntSchema, int>(output,
            new(4, new Dictionary<string, object>()));
    }

    sealed class Processor : IStageProcessor<IGraphicsStageContext, Device<IntSchema>, Device<IntSchema>>
    {
        public ValueTask<ValueLease<Device<IntSchema>>> PrepareAsync(
            StagePreparationContext lifecycle, IGraphicsStageContext services,
            ValueLease<Device<IntSchema>> input,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var gpu = services.Graphics;
            PlanBuffer<int> source = gpu.ReadBuffer(input, IntSchema.Elements); // 宣言だけ。cast不要。
            var storage = gpu.Plan.CreateBuffer<int>(new()
            {
                Count = 4, Usage = BufferUsage.CopySource | BufferUsage.CopyDestination
            });
            var pass = gpu.Plan.AddPass("copy");
            pass.Read(source, source.Range,
                new(PipelineStage.Copy, ResourceAccess.CopyRead));
            var output = pass.Write(storage, storage.Range, PlanWriteMode.Discard,
                new(PipelineStage.Copy, ResourceAccess.CopyWrite));
            pass.Copy(source, source.Range, output, output.Range);
            return ValueTask.FromResult(gpu.Publish<IntSchema, int>(
                output, new(4, new Dictionary<string, object>())));
        }

        public void Dispose() { }
    }
}
~~~

- **省略した定義**: IntSchemaはint要素、stride sizeof(int)のISchemaを返す作者schemaとし、公開static readonly ElementsへBufferSchemaBinding<IntSchema, int>を初期化する。runtime/moduleの開始とowner pump、入力import・独立使用leaseは呼出し側が用意する。
- **共通計画からの見え方**: 2個のcopy passとその間のresource依存として検査できる。processorはinvocationの可変状態を保持せず、宣言scope終了後の追加を拒否する。

### 共通GPU計画と資源binding

全入口を可視な資源version・pass・argument宣言へ展開し、bindingとnative準備を記録前に完了する。

### 資源versionと物理identity

内容versionを不変にし、物理allocationの別名・view・使用範囲を共通identityへ正規化する。

- **保持情報**: 共通IRは論理ID、version、view/range、producerとread/write use、kernel、argument recipe、観測可能な出力を持つ。importはdevice世代とphysical allocation identityで正規化し、同一実体の別名を独立snapshotにしない。
- **write**: 入力version・範囲・full discardまたはpreserveを明示し、新versionを返す。旧handleを最新内容へ更新しない。partial preserveは未変更領域も読むRMW、partial discardの範囲外はUndefinedとして読出しを拒否する。
- **競合**: 同versionの複数writerを禁止する。非重複更新は範囲検査付き明示mergeで後継versionへ合流し、重複writeは直列化する。同passのtexture sample/write feedbackを禁止し、buffer RMWは能力に合う一つのReadWrite useにまとめる。
- **旧内容の保存**: version追加は自動copyではない。旧readerをwrite前へ順序付けできれば同allocationを使う。上書き後も旧内容が必要なら別配置または明示copyで保存し、保存不能・cycle・予算超過はcompileを失敗させる。
- **frame間と外部利用**: sessionがframe間import競合を追跡し、実行hostが受理済submission依存と未送信frameのticket順を守る。session外にはacquire/releaseと実completionを持つinterop leaseを要求し、追跡不能な競合利用は排他的貸出に制限する。
- **分類と課金**: imported・transient・persistent・exported・artifactを分ける。借用allocationを破棄せず使用leaseを保持する。export保持画像やGPU使用中cacheをalias/evictionしない。bytesはowner単位一回、仕事量はinstance単位で課金する。

### 引数登録と物理binding

共通BindingPlannerが全live taskを検査し、不可分なdraw/dispatchごとに安全なtable groupを確定する。

- **入力と分割**: shader ABI、参照closure、view/range、実行kind、attachment、backend上限を受け取る。共通管理はnative table一枚を意味せず、安全に共有できる単位だけまとめる。group変更で描画順を変えない。
- **再利用と所有**: 既存ArgumentTablePlanの予約・重複除去・partition・一括公開を再利用する。ShaderResourcesは一draw/dispatchの制限viewとする。componentはtableを作成・所有・直接登録しない。tableはownerや同期器ではなく、共通台帳と同identityを使う登録機構である。
- **数値と参照の転送**: C#転送配置と既存wire ABIを維持する。生成器へsymbolic typed field token、resource use、argument recipe、relocation情報を加える。数値は既存配置へcopyし物理参照だけ後確定する。reflectionとの一致を検査する。数値の別配置はreflectionから再構築しない。
- **alternate codec**: 元の型付きshader-data bufferを保持し、同wire契約のcodecから転送する。CopyFromはRootParameter・ShaderTypeName・TransferSize・ReferenceCountを事前照合し、writerも領域と完了を検査する。同配置の出力はcodec作者契約、TransferFieldsは任意診断とする。CPU転送はUpload mapping中だけ許可し、記録前にUnmapする。
- **依存の権威**: shader fieldのBindで型・scope・version・view/range・shader stage/accessを照合し、依存とbindingの共通の権威とする。attachment、copy、vertex/index、indirectのshader field外使用は別宣言し、定数Setで参照を偽装しない。
- **動的参照とcoherence**: 動的resource配列の全到達先集合・索引範囲・最大要素数・upload容量を事前宣言する。shader-data中の推移的参照もcodegen/relocation metadataで列挙し、集合外参照・無制限探索を拒否する。同patched payloadを読む単位は同table domainを要求し、domain変更時はcanonical内容から別payloadへ再patchする。
- **容量検査**: logical capacityとphysical descriptor数を分ける。slot span、RO/RW、root/remap/helper、stage/combined/attachment、range size/alignment、実ABIを含める。一draw/dispatch単独の上限超過はtable分割だけでは解消しない。合法な別kernel構成を明示選択するか失敗とし、精度・処理を黙って変えない。
- **whole-table**: 選択tableの書込み済み全登録を物理bindする。未使用descriptorも個数・alias検査から除外しない。共有tableがattachment/sample競合などを露出する場合は別tableにし、pass-local subsetへの自動投影を仮定しない。
- **物理露出と生存**: semantic ResourceUseとは別に全登録からPhysicalBindingUseを作る。allocatorは両保持区間のunionでallocation/view/registrationをpinし、state・usage・alias・予算を検査する。未使用RW descriptorから実writeやversionを作らず、semantic依存と明示rootでcullし、物理露出でdead producerを復活させない。
- **persistent payload**: canonical内容から再patchするか、参照先allocation/table generationをまとめた独立leaseを保持する。tableだけ交換してbufferを使い回さず、in-flight payload/slotを再番号付けしない。immutable table再利用は全登録ownerをpinし保持量を計上する。

### native準備と記録の分離

table確定とtyped uploadのUnmap後、固定owner上でnative root・PSO・bindingを準備してからRecordへ渡す。

- **準備内容**: PrepareRender/PrepareCompute/PrepareMeshでattachment形式、depth、render state、index形式、表の世代、型付き引数を照合し、root storage・PSO・descriptor/bind groupを準備する。失敗時もcommandが新ownerを保持し回収を再試行できる。
- **不変identity**: NativePreparationIdentityは不変wire内容と参照の識別tokenである。native ownerでも、他commandへ準備物を移す権限でもない。
- **記録経路**: 通常generic SetArgumentsがcommand-local準備済みentryを選ぶ。Recordはstatic ABI getterやwriterを再実行せず、資源確保・map/upload・PSO/descriptor生成へfallbackしない。
- **zero-rootと拒否**: root bytesがなくてもentryを選ぶ。bytes省略と準備省略を混同せず、未知・期限切れtoken、型・state・table世代の不一致は記録を失敗させる。
- **退役順**: commandをtable・view・allocationより先に退役する。未実行preparationにexportが残る場合も最後のlease解放を同じ再試行可能なcommand-first回収へ通す。待機取消しやexport保持をGPU完了証明に代用しない。

### 契約と API 差分

以下は固定基準コミットに対する提案宣言であり、基準実装の機能とは扱わない。既存wire ABIと借用allocationの所有権は維持し、呼出し側も新しい宣言・所有契約へ移行する。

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
+    // 以下は直接Pipeline/低水準copy例で使う本ADRの追加API。
+    public sealed record GraphicsStageRequirement(int MaximumPasses,
+        int MaximumResources) : IStageExtensionRequirement;
+    public interface IGraphicsStageContext : IPipelineContext
+    { GraphicsStageCapabilities Graphics { get; } }
+    // 複合能力は作者が明示する。自動union推論は行わない。
+    public interface IGraphicsExecutionContext : IGraphicsStageContext, IExecutionStageContext;
+    public sealed class GraphicsContextFactory : IPipelineContextFactory<IGraphicsStageContext>, IDisposable
+    {
+        // 同frameのauthority、scope期限、予約とowner台帳を必須で接続する。
+        public GraphicsContextFactory(GraphicsFrameScope frame);
+        public IPipelineContextBinding<IGraphicsStageContext> Bind(StagePreparationContext lifecycle);
+        public void Dispose();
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
+        // canonical typed root登録。Hostもopaque bundleも同runへadmitする。
+        // schema/有限extent・全opaque子を検証、保持量を予約してからcaptureする。
+        // HostはCPU内容への独立使用権を台帳で保持。外部ValueLeaseは受け入れない。
+        public PlanValue<T> Input<T>(T input);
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

- **低水準**: IArgumentTable、IGpuRef、IShaderArguments、Graphics command APIは共通基盤と宣言済direct segmentが使用する。既存wire ABIを変えず、管理componentへ独立所有を戻さない。直接systemの既存資源もinterop使用leaseで同じledgerへ接続し、台帳外で勝手にSubmitしない。
- **[GRAPHICS-0032](GRAPHICS-0032-drawing2d-shared-argument-tables.md#決定)の「Pass 宣言、容量、参照の契約」「Materialize、module、所有期間」**
  - **変更**: pass全体固定の容量単位とRecord時materializeを、宣言済draw/dispatch単位とepoch Prepareへ変更する。
  - **維持**: 不可分実行の容量検査、描画順、間接参照のtable coherence、GPU完了まで保持。
- **[GRAPHICS-0035](GRAPHICS-0035-csharp-authoritative-shader-transfer.md#決定)の「共通の参照情報とbackend固有の所有」「グラフの参照準備と実行時照合」**
  - **変更**: symbolic参照recipeと共通の登録・後確定を追加し、component別所有を除く。
  - **維持**: C#転送配置、数値copy、既存wire参照ABI、whole-table binding、低水準の明示操作。

## 検討した代替案

- allocatorだけ共通化する: 確保の重複を減らせるが、生存判定と登録表の世代、payload、送信証跡が別計画のままで不十分である。
- 全処理を一つのtableへ登録する: 管理は単純だが、whole-tableの物理露出、attachment競合、binding上限、不要な保持を解決できない。

## 結果と影響

全入口を資源version・使用範囲・有限recipeへ展開し、共通compilerが配置とbindingを決める。native資源・table・payload・PSOをPrepareで確定し、Recordは準備済み仕事だけを記録する。

- **資源の受入条件**: sharingと異context/ROI、旧version保持、partial RMW、frame間import競合、range/view差を検証する。全table登録のPhysicalBindingUse、RO/RW、attachment/combined制限、binding域を跨ぐshader-data、relocation、immutable table全owner保持を含める。

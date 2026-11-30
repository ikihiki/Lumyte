# ADR-GRAPHICS-0059: 相互に参照するGraphicsの公開境界を一つの契約にまとめる

- 状態: 採用
- 日付: 2026-11-30
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`

## 背景

Graphicsの作者は、builder・frame・compile結果・送信台帳が互いを引数や戻り値として使う公開境界を、一つの契約として理解する必要がある。型を機能別に宣言すると相互参照が循環し、利用する前提を順に読めない。

## 決定

同じ所有台帳を接続する相互参照型を一つの公開契約に集約する。型付きCoreの契約を前提にし、frontend固有の効果・Graph・2D宣言や機能別の算法は含めない。

### 利用者の変更前・変更後

公開型・メンバー・契約と呼出し側の記述は変更しない。変更前は独立して読めない相互参照の宣言が分散し、変更後は同じ公開境界で一意に確認できる。これはAPI追加や新しい実行器の導入ではない。

### Graphicsへの能力と所有の接続

CpuValueはICpuPipelineValueを満たす作者の値であり、Host/Deviceやownerを含めない。初期化と結果leaseの具体的な利用処理は省略するが、失敗時にもcontextsをdrain完了まで保持する。GPU・GraphicsDeviceSession・ExecutionRuntimeは不要である。

- **接続の方向**: IGraphicsStageContextだけを要求するStageは、それを継承するIGraphicsExecutionContextのgraphへ接続できる。逆方向と必要能力のないgraphへの接続はコンパイルエラーにする。複数能力は作者がcomposite interfaceを明示し、Stage列からinterfaceのunionを自動推論しない。

- **供給と権限**: `IPipelineContextFactory<out TContext>`が呼出し単位のbindingを貸す。bindingのlifecycle authorityは要求検証・opaque値検証・owner台帳への接続だけを担い、サービス取得口ではない。純粋CPUではauthorityを省略でき、その場合opaque値を拒否する。Graphicsでは同frameのauthorityを必須にし、公開前にownerを必ず台帳へ登録する。contextの型検査はframe所属・scope期限の動的検証を代替しない。CoreのOwnとauthorityのOwnは同じ台帳への一回の移管であり、二重所有・二重Disposeを作らない。binding.Disposeは使用leaseの返却だけで、GPU使用中のownerを解放しない。

- **native ownerとの区別**: GraphicsDeviceSessionのGraphicsExecutionModuleと固定owner pumpは、Stageが任意にExecutionを使う契約とは別接続である。本判断だけでframeのnative hostからExecutionRuntimeが不要になるとはしない。

- **検証の迂回禁止**: generic Read/Publishもbinding authorityの値検証を通す。Graphics便宜APIを使わなくても全opaque子のframe所属とread producer依存を照合する。独立ownerは公開前に失敗しても回収台帳へ残す。

- **再帰bundle**: DeviceとDeviceを含むbundleはCPU可読にしない。任意objectをreflection探索せず、対応するbundleが全ての子を列挙する。IImmutablePipelineInputは不変metadataの宣言であり、Device不在の証明ではない。

- **CPU作者契約**: 独自payloadはICpuPipelineValueで、Host・Device・ValueLease・ownerなど所属や寿命を持つ値を再帰的に含まないことを申告する。Deviceを含む構造はbundle契約で渡す。

- **application入力の個数**: schemaのないIImmutablePipelineInputのElementCountを1と推測しない。PipelineBudget.MaxInputElementsへ有限の上限を明示し、Buildはその上限でDescribeする。入力admissionで超過をprocessor開始前に拒否する。中間の動的metadataにはproducerのOutputMaxElementsを要求し、同期・非同期の出力公開でもその上限を照合する。scalarとschema由来のextentは別に扱う。Graphicsのsession.BuildもPipelineBudgetを明示引数で受け取り、不変templateへ捕捉する。Describeと実入力admissionは同じMaxInputElementsを使い、GraphicsPlanningBudgetのnative予算から推測しない。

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
+        public GraphicsFrameScope CreateFrame();
+        // 1以上かつ予算内の有限上限。同sessionのidentity/回収ledgerを共有。
+        public GraphicsSubmissionBatch CreateSubmissionBatch(int maximumSegments);
+        // CPU専用factoryはdeferred processor wrapperへ。GPU/転送factoryは
+        // planning契約必須。構造が事前宣言不能ならBuildで明示失敗、Run/fallback禁止。
+        public GraphicsPipelineTemplate<TContext, A, O> Build<TContext, A, O>(
+            IPipelineDefinition<TContext, A, O> definition, PipelineBudget pipelineBudget)
+            where TContext : class;
+        public GraphicsExecution CreateExecution(PreparedGraphicsExecution prepared);
+        // 登録済batch/部分prepareもGPU側をdrain。surface未releaseのpinは残し、
+        // hostの明示release確認後にRetireを再試行する。surfaceを暗黙Presentしない。
+        public ValueTask DrainAsync();
+        public ValueTask RetireAsync();
+        // 使用中/隔離中は拒否。暗黙wait/device破壊はしない。
+        public void Dispose();
+    }
+    public sealed class GraphicsFrameScope : IDisposable
+    {
+        // 上位のRenderGraph/効果型へ逆依存しない共通builder。
+        public GraphicsPlanBuilder Plan { get; }
+        // Execute前だけ。同frame最終出力をroot化し、最大extent/retained予算を予約。
+        public GraphicsImageExportReservation ReserveImageExport(PlanImage output);
+        // 通常経路。呼出し時に一回だけframeを消費し、compile/prepare/execute/正常退役を統合。
+        // 失敗/取消し後の再実行も拒否。受理不明のownerはsessionの回収台帳に残す。
+        public ValueTask ExecuteAsync(CancellationToken cancellationToken = default);
+        // 同じatomic one-shotを消費。Seal済予約では唯一のrecord継続。
+        // 単一epochだけ。finished buffersとticketを返しSubmit/Present/Waitなし。
+        public ValueTask<PreparedSubmissionSegment> RecordForSubmissionAsync(
+            GraphicsSubmissionBatch batch, CancellationToken cancellationToken = default);
+        // 高度な明示経路。同じ実行権を消費し、統合ExecuteAsyncとの併用を拒否する。
+        public ValueTask<CompiledGraphicsPlan> CompileAsync(CancellationToken cancellationToken);
+        public ValueTask RetireAsync();
+    }
+    // compiledが発行。default/foreign/stale・Prepare後の予約追加を拒否。
+    public sealed class GraphicsImageExportReservation : IDisposable
+    {
+        // 全producer成功・GPU完了・command退役後だけ。通常/高度経路の共通公開条件。
+        public GraphicsExportedImage Value { get; }
+        public GraphicsImageExportUseLease AcquireUse();
+        public ValueTask RetireAsync(); // 独立useは維持、失敗時は台帳に保持して再試行。
+        public void Dispose(); // 固定owner上だけ。未完了/隔離中の強制解放は拒否。
+    }
+    public sealed class PreparedGraphicsExecution : IDisposable
+    {
+        // 初期Prepare後、CreateExecution前に一予約一回だけ独立ownerを取得。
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
+    public sealed class GraphicsExecution : IDisposable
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
+        public InteropImageVersion AddFrame(GraphicsFrameScope frame, PlanImage output);
+        // 同一取得imageの最終versionだけ。Present状態へのbarrier/rootを追加。
+        public void ExportForPresent(InteropImageVersion output);
+        public void Own(IDisposable useOwner);
+        // 最初のawait前に全frameをatomic claim/freeze。単一epochだけ。
+        // 全manifest→共通compile→境界barrier。Submit/Presentなし。
+        public ValueTask SealAsync(CancellationToken cancellationToken = default);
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
+    public sealed class CompiledGraphicsPlan : IDisposable
+    {
+        // Export済の最終PlanImageだけ。Prepare前に論理producer/epoch/最大保持量を予約。
+        public GraphicsImageExportReservation ReserveImageExport(PlanImage output);
+        // 一回だけ。最初の区間を準備し、全epochの実行/ownerを代表するpreparedを返す。
+        // 後段の区間準備は唯一のGraphicsExecutionが内部で進める。Submitなし。
+        public ValueTask<PreparedGraphicsExecution> PrepareAsync(CancellationToken cancellationToken);
+        // export/useを含むprepared ownerが残れば拒否し、回収台帳で再試行可能。
+        public ValueTask RetireAsync();
+    }

 }
~~~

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

## 検討した代替案

- 型を機能別の本文に分散する: 短い一覧になるが、context factoryとframe、frameとcompile結果・batchの相互参照を切れない。宣言を変えず一つの境界契約にする。

## 結果と影響

作者は共通の公開境界を先に確認できる。実行・binding・送信の算法、所有権の状態遷移と利用例は各機能の判断として分離し、公開宣言を複製しない。

# Lumyte.Graphics.Pipelines

共通Graphicsの型付き部品APIです。各入力・CPU・非同期CPU・記録stageが、それぞれの`GraphicsStageContract<TInput,TOutput>`を所有します。`Compile(output)`は接続済み契約を集約し、pipeline全体のContractや引数mapを受け取りません。RenderGraphへの依存はありません。

```csharp
using Lumyte.Graphics.Pipelines;

var number = new GraphicsInputField<int, int>("number", value => value);
var shape = new GraphicsShape<int>([]);
var inputContract = new GraphicsStageContract<int, int>(
    new([number]), shape, [], [], GraphicsStageEffects.None,
    inputProjection: projection => projection.Value(number));
var contract = new GraphicsStageContract<int, int>(
    shape, shape, [], [], GraphicsStageEffects.None);
var author = new GraphicsPipelineTemplateBuilder();
GraphicsValue<int> input = author.Input(new GraphicsInputStage<int, int>(inputContract));
GraphicsValue<int> output = author.StageAsync("prepare", input,
    new GraphicsAsyncCpuStage<int, int>(contract, async (_, value, token) =>
    {
        await Task.Yield();
        token.ThrowIfCancellationRequested();
        return checked(value * 2);
    }));
using GraphicsPipelineTemplate<int, int> template = author.Compile<int, int>(output);
using var graph = new GraphicsPipelineBuilder(device, "frame");
graph.Invoke(template, 3);
using CompiledGraphicsPipeline plan = graph.Compile();
await plan.ExecuteAsync(); // GPU完了と内部command/submissionの解放まで待つ。
```

## 資源と記録

入力stageの`GraphicsNativeResourceField`が静的descriptor、native取得、初期state/scopeを宣言します。通常stageは`GraphicsResourceField`と論理resourceを使い、`Origins`に引き継ぎか新規allocationを宣言します。通常のCPU入力フィールドへGPU資源を隠さないでください。取得関数はInvoke時に一度だけ評価し、descriptor、出所、初期同期と別名を検査します。

`GraphicsResourceAccess`、`GraphicsReferenceRequirement`、`GraphicsResourceExport`で読み書き・固定shader参照・末尾同期を宣言します。未初期化read、範囲外アクセス、外国field、未宣言のreferenceを拒否します。`GraphicsCpuStageContext`はnativeやCommandsを公開せず、宣言済みUploadへの書込みと部分ownerの即時移譲を扱います。`GraphicsRecordingStageContext`は同期の資源解決、宣言済みビューとrender/compute encoderだけを提供します。

CPU部品のshader accessは、固定参照のABIと後続のGPU用途を宣言するメタデータです。参照を取得してもGPU内容を読んだり初期化したりしたことにはせず、それだけでは外部GPU書込みのrootにもなりません。宣言は参照の範囲検査、表への登録、容量と保持期間の検査に使います。CPU部品ではHostスコープだけを実行時のアクセスとして扱い、実際のGPU依存・状態遷移・初期化は同期記録部品のaccessから決定します。UploadへのHostWriteの後は、明示したCopyWrite転送を終えてからShaderRead描画へ接続してください。未初期化GPU読取りと、読取りを含むdiscardの拒否は維持します。

ビューはaccessの`GraphicsResourceRange(view)`へ正確なrecipeを宣言します。既定recipeもdescriptorに基づく正規化後の一致が必要です。同じ挿入・論理画像・recipeを重複除去し、別挿入は別に数えます。展開済み計画の上限4096をnative確保前に検査し、記録中には宣言を追加しません。ビューは計画から借用し、直接Disposeしないでください。

`Stage`は同期CPU/記録、`StageAsync`は非同期CPU、`SubPipeline`は静的子境界です。子の返却値と全終端の完了依存を親へ返し、子の中間値は持ち出せません。静的factoryは作者時点に一回だけ実行し、準備/記録中にtopologyを追加しません。

命令型の`AddPass`/Create/Import/Use/DependsOnは共通作者APIではありません。[RenderGraph adapter](../Lumyte.Graphics.RenderGraph/README.md)では具体的な資源を専用の作者へ取り込み、`Compile()`で単独記録するか、引数なし`CompileToTemplate()`で一度だけ挿入できる資源付き定義を作り、通常の`Invoke(template)`へ接続します。2Dなどの入力未束縛の型付き定義は、それぞれの入力stageとframeを使います。実例は`samples/Lumyte.Graphics.Shared/RenderGraphExercise.cs`、共通stage部品は`Lumyte.Graphics.ImageEffects/EffectGpuPass.cs`、完全な公開契約は[GRAPHICS-0074](../../../docs/adr/graphics/GRAPHICS-0074-contract-based-graphics-pipelines.md)を参照してください。

## 実行と所有権

単一のneutral compiled runがCPU準備→参照確定/Upload→同期記録を実行します。CPU準備の失敗後は記録を開始せず、開始済み作業とUploadを終了までdrainします。例外型だけでキャンセルを判断しません。不要stageとallocationはcullし、宣言済みObservable副作用は保持します。`GraphicsOutputSelection.None`は純粋な返却値をrootにしません。

コンパイル済みのplanは`ExecuteAsync(CancellationToken)`で実行します。deviceを持つplanがcommand bufferを内部生成し、準備、記録、Finish、Submit、実GPU完了待機とhandle解放を行います。command bufferを引数に渡さず、公開のRecord/RecordAsyncは提供しません。一回実行で失敗時も消費されます。各contextとencoderはcallback-scopedです。encoderをEndしてから返し、callback内でFinish/Submit/Wait/資源解放を行わないでください。surfaceのAcquire/Presentは別のホスト責務です。

`GraphicsPipelineSession.ExecuteAsync` はGPU完了まで待ちます。同じデバイスの同じキューに後続の描画を送る場合は、`await session.SubmitAsync(definition, input)` で送信成功時に `GraphicsPipelineSubmission` を取得できます。診断用のラベルは省略できます。外部から渡した中間画像を後続の描画で読み取る場合は、書き込みから読み取りへのバリアを記録します。セッションの再利用や入力の解放に先立ち、後続の描画に失敗した場合も `await submission.Completion` でGPU完了、状態公開、解放の結果を確認してください。共有画像は後続の描画も完了するまで保持します。

失敗時に借用した画像の返却を判断する場合は、呼び出しごとに `var attempt = new GraphicsSubmissionAttempt();` を作り、`await session.SubmitAsync(definition, input, attempt: attempt)` に渡します。呼び出しの終了後に `attempt.State` を確認します。`NotSubmitted` はキュー到達前のため、この送信によるGPU待ちは不要です。`Accepted` では `attempt.Submission` が返却値と同じ完了を追跡します。`Unknown` はキューから受領を確認できなかった状態で、ネイティブ処理が始まっている可能性があります。GPU完了またはデバイスの退役を確認するまで、その画像を再利用しないでください。

planは内部submissionとcommand bufferを安全に解放してから、ビュー→allocation→外部所有者を解放します。送信前の取消ではGPU作業を行いません。送信後は取消不能の待機でGPUをdrainしてから取消を通知します。GPU成功時の状態は取消通知より先に公開します。完了不明の失敗ではhandleと資産を保持し、同期Disposeは待機や解放をせず拒否します。`DisposeAsync`で非同期drainと解放を再試行できます。Sessionは待機と解放までbusyを保ち、Execute/Reset/Disposeの重複を拒否します。解放失敗は同じownerからretryでき、借用deviceを破棄しません。出力Get系APIは正常なGPU完了後の借用で、別submissionから使う場合も全使用終了までplanを保持します。

## 診断と検証

[診断 adapter](../../Diagnostics/Lumyte.Diagnostics.RenderGraph/README.md) を既存診断の execution point に登録し、scoped observer を graph constructor に渡します。通常は CPU compile／record 時間と件数を集計し、指定間隔で既存の収集・通信経路へ公開します。失敗ログには graph／run／frame の識別子を含めます。observer 未指定または `IsEnabled == false` なら計時・通知・trace scope を行いません。

`graph.Id` は builder ごとの固定 ID、`plan.Run.RunId` は Compile ごとの ID です。`Compile(frameId: 42)` の FrameId はアプリケーション側の任意の frame 番号で、0 は未指定です。同じ run を Record と失敗通知にも使います。

通常の `Compile()` は詳細 snapshot を作りません。構造を調べる一回だけ、次のように明示要求できます。

```csharp
using CompiledGraphicsPipeline captured = graph.Compile(
    frameId: 42, capture: new GraphicsPipelineCaptureOptions { MaxBytes = 4 * 1024 * 1024 });
if (captured.Snapshot is GraphicsPipelineSnapshot snapshot)
{
    // snapshot.Passes／Resources／Dependencies／Barriers を検査する。
}
// 事前の推定保持 byte 数が上限を超えると Snapshot は null。実行 plan は利用できる。
```

診断経由では `request-capture` が返す `capture-id` で一回の Compile を指定し、`get-capture`／`get-pass`／`get-resource`／`get-dependency`／`get-barrier` を取得します。後続 frame が進んでも ID が指す snapshot は変わらず、revision による再取得は不要です。保管数・byte 数・有効期限を adapter の options で制限します。GPU timestamp、resource 内容、replay、複数 graph／frame をまとめる capture は扱いません。

設計と clear→copy、Present、shader data、診断登録の使用例は [GRAPHICS-0015](../../../docs/adr/graphics/GRAPHICS-0015-render-graph.md) を参照してください。

```sh
dotnet test tests/Graphics/Lumyte.Graphics.RenderGraph.Tests -c Release
LUMYTE_GRAPHICS_GPU_TESTS=1 dotnet test tests/Graphics/Lumyte.Graphics.Tests -c Release --filter FullyQualifiedName~RenderGraphTests
```

GPU／Browser は共通 `RenderGraphExercise` で部分 buffer upload→temporary→readback、texture clear→copy→readback と別々の array layer への clear の値を検証します。単一 queue と allocation 全体の追跡を扱い、pool／alias、subresource、複数 queue／Timeline semaphore、再実行可能な compile cache は後続で設計します。

## 複数の拡張と所有権

`GraphicsPipelineExtensionsBuilder`へ型ごとのfactoryを明示登録し、`BuildAsync`で準備済みの`GraphicsPipelineExtensions`を作ります。同じ型の重複登録を拒否し、完成した構成は変更せず複数のgraphへ渡せます。登録時にはロードせず、非同期の準備はBuildAsyncが登録順に実行します。graph用のfactoryは準備済みの環境からgraph固有の状態を作ります。

```csharp
using var extensions = await new GraphicsPipelineExtensionsBuilder()
    .Add(static graph => new AppImports(graph))
    .Add(static graph => new LayerImports(graph, graph.GetExtension<AppImports>()))
    .BuildAsync();

using var graph = new GraphicsPipelineBuilder(device, extensions: extensions);
AppImports imports = graph.GetExtension<AppImports>();
LayerImports layers = graph.GetExtension<LayerImports>();
// importsとlayersは同じgraphへpassを追加し、必要な所有権をgraph.Retainへ渡す。
using var plan = graph.Compile();
```

非同期の準備は`AddAsync<T>(prepare)`へ登録します。prepareは`ValueTask<GraphicsPipelineExtensionFactory<T>>`としてgraph用factoryと任意のownerを返します。BuildAsyncは開始後一度だけ実行でき、成功後は戻り値の構成を再利用します。既にキャンセル済みの場合は開始せず、builderを変更・利用できます。失敗・キャンセル時は所有権を受け取った逆順にownerを解放し、解放にも失敗した場合は両方の例外を通知します。その場合はbuilderが未解放のownerと依存先を保持するため、独自のownerを使う側はbuilderを保持してDisposeを再試行してください。Build中の登録・再Build・Disposeは拒否します。

`AppImports`と`LayerImports`は利用者の拡張型の例です。各factoryはgraph内で初回取得時に一度だけ呼ばれ、型付き状態を共有します。`GetOrAddExtension<T>(fallback)`は登録済みfactoryを優先し、未登録の場合だけモジュールの既定factoryを使います。循環するfactoryや生成失敗はそのgraphの継続利用を拒否します。明示的な型登録なのでReflectionやActivator、描画時のDI解決は不要です。拡張の登録順がGPUの実行順を決めることはなく、passの資源宣言と依存関係を使います。

factoryが返す状態やimportsは借用ビューであり、型がIDisposableでも自動では解放しません。固定GPU資源やLeaseは`IGraphicsPipelineLifetime`として、準備を始める前に`graph.Retain`へ登録します。`graph.Compile()`が全拡張の所有権を一括してplanへ移し、Compile前の放棄は`graph.Dispose()`が返します。移譲後のgraph.Disposeはplanの資源を解放しません。factoryが保持する長期所有権は`Add(factory, owner)`の登録成功時にbuilderへ渡し、BuildAsyncの成功時に構成へ移します。既に発行したgraphのLeaseと構成の所有者は別の寿命です。

`Validate`はRetain時、Compileの移譲時、Record前に呼ばれます。所有権は登録の逆順で返し、依存先より利用側を後から登録します。解放が失敗したらそこで停止し、未解放部分と依存先を保持して同じ所有者のDisposeで再試行します。Compileの検証失敗ではgraph側に所有権が残ります。既存のraw import APIは借用のまま使え、構築済みplanへの低水準の`CompiledGraphicsPipeline.Retain`も利用できます。

ResourceManagerからの取得・世代検証は`Lumyte.Resources.Graphics`の拡張が担当します。共通基盤はその型やパッケージを参照しません。

## struct引数と明示的な要素範囲

All IShaderArguments-consuming root, buffer, slice, factory and Graph/resource APIs
require `where T : struct, IShaderArguments`, allowing managed IGpuRef fields.
Providers are mutable partial structs/record structs, not classes. Ordinary
interface-free unmanaged paths are unchanged. Generated readonly Write copies
only private unmanaged wire before getters; in/ref readonly generic dispatch may
defensively copy the outer struct. Generated partial property implementations retain
the declaration readonly modifiers rather than synthesizing readonly get. Argument
Capture retains DiagnosticType plus a cached static generic DiagnosticFields callback,
never the input struct, boxing or an instance closure. Capture/Copy do not invoke it;
explicit GetDiagnosticFields and `Fields<T>(in T)` use lazy direct T.TransferFields
static dispatch, including generated metadata on Browser/NativeAOT. Type-only
unknown-T reflection and raw unmanaged reflected offsets remain unavailable on AOT.
JIT retains reflected-field fallback for handwritten unmanaged arguments with default
empty TransferFields; managed outer structs without static metadata return empty
diagnostics, not numeric transfer of managed layout. Browser build success does not
establish AOT publication or runtime execution; both remain untested.
Graph compilation does not cache values or discover dirty elements. The caller
selects CopyFrom/CopyBuffer whole-element ranges, edits array elements by ref or
writeback, and owns upload-source lifetime and immutability until GPU consumption.
There is no field-range upload, automatic dirty tracking or coalescing. default(T)
and array elements skip constructors and keep references null until the caller fills
them; encoding rejects null root references. DrawingInstruction new() retains -1
resource indices and default! reference initialization, not valid GPU references.
ShaderRootArguments remains a reference-only metadata class, not a shader provider.

## シェーダー入力と実行

passの入力はUseTexture、UseBuffer、UseShaderDataBuffer、UseSamplerで宣言し、通常のIShaderArguments型とcodecを使います。別callbackから保存した参照の取得元は許可条件ではなく、検証ONの照合は使用passの正規化resource identityとread／write権限に従います。

The following example is inside ImageEffects and reuses its existing internal EffectArguments. Applications likewise reuse their own ordinary argument types. The caller supplies the matching pipeline, source/target, samplerDesc, bounds, opacity, width/height and sampleRead/colorWrite scopes. Creation/import, using directives including System.Numerics, export, ExecuteAsync and failure cleanup are omitted. Retain the compiled plan and borrowed resources through GPU completion.

```csharp
graph.AddPass("sample", context =>
{
    var arguments = new EffectArguments(
        context.GetGpuRef(source),
        context.GetGpuRef(source),
        context.GetGpuRef(samplerDesc),
        bounds, bounds, bounds, new Vector4(3, 0, 0, opacity),
        Vector4.Zero, Vector4.Zero, Vector4.Zero, Vector4.Zero, Vector4.Zero);
    using GraphicsPipelineRenderEncoder render = context.BeginRenderPass(new()
    {
        ColorAttachments = [new()
        {
            Texture = target,
            LoadOp = AttachmentLoadOp.Clear,
            StoreOp = AttachmentStoreOp.Store,
        }],
    });
    render.SetPipeline(pipeline);
    render.SetRenderState(new() { ColorTargets = [new()], Rasterization = new() { Cull = CullMode.None } });
    render.SetViewport(new(0, 0, width, height, 0, 1));
    render.SetScissor(new(0, 0, width, height));
    render.SetBlendConstant(new(0, 0, 0, 0));
    render.SetStencilReference(0);
    render.SetArguments(in arguments);
    render.Draw(3);
}).UseTexture(source, TextureState.Sampled, sampleRead)
  .UseTexture(target, TextureState.ColorAttachment, colorWrite)
  .UseSampler(samplerDesc);
```

- Sampled shader-read UseTexture admits the default view. UseTexture(texture, viewDesc, TextureState.Sampled, scope) admits an exact view. Attachment/copy-only declarations do not create sampled bindings.
- UseBuffer／UseShaderDataBufferのoffset／countは具体化する登録範囲を指定します。Graphの検証ONの許可判定はallocationとaccess単位であり、登録範囲の完全一致とは分離します。copy-only／upload宣言はshader bindingを作りません。
- UseSampler(desc) declares a graph-owned immutable sampler; UseSampler(sampler) declares a borrowed identity. Samplers create neither GPU barriers nor write roots. GetGpuRef accepts the same desc or object key.
- Distinct views/ranges retain their exact identities, while hazards and culling remain conservatively allocation-wide. GetGpuRef only looks up admitted keys during the declaring callback; it cannot append slots or widen access.

各実行のpass世代とnative tableの通常契約は維持します。root／buffer全体の推移的依存の照合は検証ONだけで行います。選択table全体の登録がnative上限へ収まらなければ拒否し、外部の符号化済み参照を暗黙に移動しません。

Actual BeginRenderPass attachments must match declared roles/access and cannot contain duplicates. Capacity preflight conservatively reserves all color attachments declared by the pass. Draw, DrawIndexed, both indirect variants and compute Dispatch/DispatchIndirect retain ordinary interface signatures and defaults. End/callback guards and internally owned submission/completion follows ExecuteAsync.

Built-in payload mapping/finalization uses an assembly-private bridge driven by the same exact view/range/sampler declarations. No additional module resource factory is part of the public Graph API. Direct Canvas remains graph-independent. Existing raw Commands remain the low-level interoperability escape; do not mix raw passes with an open dedicated graph encoder.

Graph admission and metadata are root-transport-neutral. Vulkan/D3D12 record native
push/root constants during Set, after Complete, optional diagnostics, preparation,
metadata creation. A cleared bounded stack span holds
ceil(wireSize/4) words until the driver command buffer copies them; it is not
the final payload owner. 検証ONだけがDraw／Dispatchで依存を更新し、全modeで数値rootを再送しません。
Draw/Dispatch never
re-emit numeric roots. No numeric CPU heap arrays, ArrayPool rentals, per-Set GPU
uniform/CBV or oversized-root fallback remain. Shared retains only immutable root/reference/admission metadata without storage,
Allocate, Seal, Dispose or IDisposable; no replacement public storage type is added.
Wgpu/Browser retain existing private concrete uniform owners through command
KeepBinding until GPU release. Vulkan/D3D12 do not KeepBinding root metadata at Set.
raw bindingは全登録とtable identityを保持し、検証層だけが依存revisionも保持します。
Set-time capacity checks reject before
allocation/publication, preserving the previous selection. Mandatory artifact
preflight is separate ABI safety, active without validation tracking: Vulkan checks
the owning device before shader-module creation; all D3D12 pipeline/partial paths
check before native pipeline creation. Every app ConstantBuffer is checked by its
actual root name and logical ShaderDataLayout.Root.Size, excluding lumyteDrawInfo
and __lumyte_schema_ entries; a logical 232-byte D3D12 root padded to 240 bytes is
valid because it loads only 58 DWORDs. Wgpu/Browser uniform emulation,
padding and native binding limits remain backend-private. Shared/Graph add no
Wgpu/Browser feature dispatch; target-aware shader emission is a separate concern.
No public hierarchy, friend assembly or immediate API is added.

Vulkan/D3D12 render and compute encoders guard codec/preparation with
_settingArguments: reentrant Set, pipeline changes, End and Draw/Dispatch are
rejected. SetArgumentTable remains allowed for Graph preparation’s autobind.
After callbacks, the captured pipeline’s ValidateAlive, owner.ValidatePass and
pipeline-identity check all precede native emission, rejecting
raw command-buffer or pipeline disposal before native use. Host failure preserves
the old root selection, but cannot undo caller-requested resource disposal, table
autobinding, or already-issued driver commands.

## 選択table全体のbindingと任意の依存検証

bindingは選択したArgumentTableの書き込み済み登録すべてから構築します。capacityの未登録holeはentryではありません。Vulkanは全texture／sampler登録をdescriptorへ投影し、buffer参照は保存済みGPU addressへoffsetを加えてinline符号化します。Direct3D12は全texture／sampler／ReadOnly SRV／ReadWrite UAV登録を投影し、各上限128／16／64／64を適用します。Wgpu／Browserは全登録から有限のbinding poolとremapを構築し、WGSLの個数はcapacityではなく実際の書き込み済み登録を基にします。native binding数・storage範囲・remap容量へ収まらなければ明確に拒否し、巨大な無効binding、追加feature・package・pool・cacheで回避しません。rootなしのshaderも明示選択tableの全登録をbindし、Wgpuは未使用のroot uniform binding 8を省略します。

全登録をbinding可能にすることは、全登録をGPU使用済みとして記録することではありません。backend-privateな登録・remapは検証OFFでも必要な機能状態ですが、同期の所有権や使用hazardを追加しません。resource寿命とCPU／GPU同期は利用者が管理します。

Graphのbarrier・依存順・cullingは、必要なresourceの正確で完全なpass宣言だけを使い、従来どおりallocation全体を保守的に同期します。検証OFFでは宣言の真実性・完全性が利用者の事前条件です。root走査、依存query、準備hook、許可集合、admission callbackの確保を行いません。table共有だけでは使用宣言になりません。

検証ONの場合だけ、Graphはrootとbuffer全体の推移的依存を、buffer allocationまたはtextureの元imageを正規化したresource object identityと宣言read／write権限の合併で照合します。native handle値の衝突判定、要素・byte範囲・view・callback取得元による許可判定は行いません。同じbufferの別宣言範囲から保存した参照も許可されますが、未宣言の別resourceとread-only宣言に対するReadWrite参照は拒否します。

GetGpuRefの具体化はこの粗い許可判定とは別です。要求offset／countと一致する登録を選び、単一要素なら既存登録からGetElementで導出できます。未登録の複数要素範囲に、より広いCountの参照を返しません。新しいslice APIや自動dirty trackingは追加しません。

## buffer全体の読み取り専用依存query

共通境界はIShaderDataSource.TryGetDependenciesだけです。ReadReferences(index)、SetTransferredReferences、SharedのShaderDataTransferStateおよびShaderBindingDependencies.Elementsは削除し、共通の書き込みAPIは設けません。

```csharp
using System.Diagnostics.CodeAnalysis;
using Lumyte.Graphics.Abstractions;

// IShaderDataSourceの宣言抜粋。手書きbackendも実装する。
public interface IShaderDataSource
{
    bool TryGetDependencies([NotNullWhen(true)] out IShaderReferenceMetadata? dependencies);
}
```

既存の有効なsourceに対する呼び出し例です。

```csharp
// falseを既知の空集合として扱わない。
if (source.TryGetDependencies(out IShaderReferenceMetadata? dependencies))
{
    foreach (IShaderReference reference in dependencies.References)
    {
        // 追跡済みのbuffer全体の依存を読み取る。
    }
}
else
{
    // 追跡利用不可。呼び出し側が宣言と同期を保証する。
}
```

raw backendのTryGetDependenciesは、数値だけのReferenceCount = 0を含めて常にfalse／nullを返します。これは追跡利用不可であり、既知の空集合ではありません。登録・remapなどの非公開機能状態は残ります。ValidationDeviceのbuffer wrapperはbuffer全体の不変な依存unionを返し、ReferenceCount = 0は既知の空集合としてtrueです。参照付きbufferの未初期化・失敗後の状態は無効で、queryはInvalidOperationExceptionとなり、buffer全体の明示再転送で回復します。部分転送だけでは回復しません。

既知状態への部分更新は旧依存とのunionを保持でき、buffer寿命内で保守的な偽陽性が残ります。全体書き直しは現在のunionを置き換えられますが、記録済みcommandが保持する旧revisionは不変です。要素ごとの配列や毎drawの行走査は不要で、検証ONのShaderBindingDependencies.Buffersが各bufferを一回だけ訪問します。

CPU CopyFromの依存更新は検証層が所有します。GPU copyも検証層のbuffer単位の非公開command overlayを使い、native copy記録成功後に更新し、queue Submit成功後にだけ公開します。失敗・未送信・破棄したcommandから公開せず、隠れたreadback・待機・数値履歴も持ちません。

### 厳密な参照数とmapped batchの契約

IShaderArgumentsのstatic abstract ReferenceCountは重複も数えた物理16-byte slot数です。backend writerは全modeで0 <= N <= wireSize / 16、WriteReferenceの超過とCompleteの不足、位置・容量・型・範囲を検査します。rootの直接参照配列とprepare hookは検証層だけが保持します。raw backendはscalar countと単一の暗黙table hintだけを保持し、非nullのSetArgumentValidationは未対応として拒否します。数値だけの追跡rootは共有empty metadataであり、未収集のnullとは区別します。

ShaderRootArgumentsはstorageを持たない不変metadata classです。Referencesはnullableでnullは未収集を表し、Createにprepareを渡す場合は利用可能なmetadataが必須です。rootの単一table hintは自動選択を補助しますが、明示SelectedTableが優先します。異なるtableが混在すればnative Set発行前に拒否します。

native CopyFromはbatch全体のmapped spanを一度だけ範囲・mapping方向・overflow検査し、row sliceへ直接書きます。Browserは一つの検査済みUint8Array viewへJS.setでコピーし、finallyでviewだけを解放します。検証層だけがHostWriteLeaseで再入書き込み・Map／Unmap／Disposeを診断します。失敗時は部分byte更新を許し、追跡buffer全体を無効にして元例外を保持します。OFFでは利用者がmappingと寿命・並行操作を保証し、追加lock・待機・pinは設けず、無効pointerを実行する試験もしません。

VulkanとD3D12はbuffer作成時の保存済みaddressへchecked offsetを加え、参照ごとのdriver queryやglobal cacheを作りません。native root即時定数、固定signature／stage、pipeline・End・callback後の再検査は継続します。残るbinding確保やBrowserコピーを含めzero allocation／zero copyは保証しません。c1bdf69以前の固定checkpoint測定はこの全table・任意追跡方式の性能結果ではありません。

## 独立した検証プロジェクト

VulkanDevice、ValidationDevice、IGraphicDeviceをそれぞれのnamespaceから読み込み、次のように選択します。

```csharp
using var raw = VulkanDevice.Create();
using var validated = new ValidationDevice(raw);
IGraphicDevice device = validated;
// 以降の子資源はすべてdeviceから生成し、validatedより先にDisposeする。
```

任意診断は[Lumyte.Graphics.Validation](../Lumyte.Graphics.Validation/README.md)のValidationDeviceで選択します。backendを借用し、すべての子資源をwrapperから作ります。rawはValidationEnabledがfalseで診断engineを持たず、wrapperはtrueです。Graphの参照準備、依存query、寿命・同期・配置診断はこの層が担当します。native backendの必須bounds／memory safety／ABI／ReferenceCount検査は継続します。既存の固定checkpoint測定からこの新しい層の性能は主張しません。

## Graphics専用テンプレート

GraphicsPipelineTemplateBuilderでdevice-freeのsymbol/pass/useを宣言し、Compileして
GraphicsPipelineTemplateを作ります。定義にはtexture・typed storage・依存・state/scope・
view/range・sampler descriptor・typed parameter・prepare/record recipeが入ります。
neutral Core PipelineTemplateのstage/edgeだけをGPUテンプレートとは扱いません。

builder.Invoke(template, textureInputs, arguments)は明示入力を検証し、毎回freshなresource/pass/binding identityへ展開します。
最後のbuilder.Compileが全挿入をまとめてculling/barrierを計画するので、opaqueな子planをRecordする方式ではありません。
引数はsnapshotし、借用の値の寿命は呼出側が守ります。native importsはtemplateの隠れた状態にせずbindingとして渡します。

テンプレートのMarkOutputはprojectionです。callerが必要なinstance.Texture(result)を最終出力としてMarkOutputします。
Explicit ExportTexture/ExportBufferは外部観測のrootです。利用しない挿入は、KeepAlive等がなければcullされます。
既存のRecord前preparation・単一shader registration owner・GPU完了後回収は同じengineに従います。

template.Disposeは新規admissionを閉じますが、挿入済みconsumerの定義を無効化しません。
partial Invokeはownerを先に保持し、失敗時はbuilderをsealedにして未公開のpartial planがCompileされることを防ぎます。
解放の失敗は同じledgerでretryできます。Prepareの部分資源も生成直後にOwnで移してください。

共通側はRenderGraphに依存しません。上位RenderGraphはtemplate作者adapterとしてのみ接続し、effectも専用templateをInvokeします。
旧RenderGraph接頭辞のhandle/context等にはbinary/source互換shimを提供しません。
profilerの既存EventSource名とencoder cleanup例外keyは収集側との接続のため維持します。
詳細は [GRAPHICS-0072](../../../docs/adr/graphics/GRAPHICS-0072-image-effect-pipelines.md) を参照してください。

Sessionの再利用照合キーは参照を含まない16バイトの型付き署名です。型・長さ・順序・記述子の全フィールドと弱参照表で発行した参照識別子を標準SHA-256へ逐次入力し、128ビットへ切り詰めます。これは数学的な衝突ゼロではなく、極小の確率的衝突リスクを受け入れる契約です。実行用の登録情報とは別に可変長比較配列を保持しません。Sessionを使わない呼び出しは署名を生成しません。

### CoreによるGPU実行のステージ化

通常実行は一つのCore実行計画で、`create-commands`、`prepare-allocations`、各`prepare-*`、
各`draw-*`、`exports`、`finish-commands`、`submit`、`gpu-wait`、`publish`、`cleanup`を進める。
各Startが実処理を行い、GPU待機は実完了後にだけCoreの完了tokenを通知する。別のスケジューラーは設けない。
最後の三つはCoreのcleanup stageとAlways依存を使い、先行処理の失敗・取消後も退役を試みる。
未送信なら待機は何もせず、公開はGPU成功時にだけ行う。完了不明の解放は拒否して所有者を保持する。
送信後の末尾を取消で抑止しないため、所有実行のCore tokenはNoneとし、送信前の明示検査と準備のtokenで取消を扱う。
正常時のhandle解放もCore stageで行うが、失敗時の最後のfinallyと非同期drain再試行は外側に残す。
したがって所有権保護の全処理まで文字どおりステージ化したとは言わない。公開ExecuteAsyncとGPU完了保証は変えない。

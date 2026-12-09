# Drawing2D pipeline renderers

Create a session, then build a policy bound to that session; supply commands at each admission:

```csharp
await using var session = new GraphicsPipelineSession(
    device, new GraphicsSessionLayoutBuilder().Build(), new());
using DrawingRenderer2D renderer =
    new StandardDrawingPipelineBuilder2D().Build(session);

using GraphicsPipelineBuilder pipeline = session.CreateBuilder();
renderer.AppendTo(pipeline, commands, new DrawingTarget2D
{
    Image = new(targetTexture, initialState, initialScope),
    Description = targetDescription,
    LoadOp = AttachmentLoadOp.Clear,
}, resources);
```

`commands` may be a `DrawList2D` or `RenderGraphDrawList2D`. The renderer stores
policy, not drawing commands, frame resources or retained analysis. Every call
snapshots and analyzes the new recording, declares a fresh common pipeline and
admits it to the receiving run. Ordinary `AppendTo` calls do not retain assets between runs. Use the session path
below to retain compatible allocations and native service leases; command analysis
still runs at each admission.

`DrawingTarget2D` carries drawing geometry and a borrowed native destination with
its exact initial state/scope. Drawing services and sampled images remain borrowed
through GPU completion and plan disposal. Sampled images default to Sampled /
FragmentShader ShaderRead; supply `imageInput` to describe their actual initial
state or substitute a descriptor-compatible native image.

## Custom component policies

`DrawingPipelineBuilder2D` produces the same renderer. `SelectCommand` selects a
real typed composer by command kind or attributes. Consecutive commands selecting
the same composer form a run; runs never cross structural layer/backdrop
boundaries. The standard layer initialization, clipping, pipeline effects and
compositing remain in painter order.

```csharp
var builder = new DrawingPipelineBuilder2D();
builder.SelectCommand(command => command is FillRectCommand2D,
    (author, input) =>
    {
        var target = DrawingStages.Target(input);
        var geometry = author.Stage("geometry", input, DrawingStages.BuildGeometry);
        var refs = author.Stage("references", geometry, DrawingStages.ResolveReferences);
        var prepared = author.StageAsync("pack", refs, DrawingStages.PrepareUploadAsync);
        var transferred = author.Stage("transfer", prepared, DrawingStages.Transfer);
        return author.Stage("draw", transferred, DrawingStages.Draw2D(target));
    });
using DrawingRenderer2D custom = builder.Build(session);
```

`Select` provides a whole-recording extension point: its predicate sees the entire
ordered command list, and its composer receives the full recording input. This is
where an independently implemented cross-command optimizer can construct actual
Stage/StageAsync/SubPipeline components. No Compute renderer is currently supplied
or claimed. Rule order is first-match; Build snapshots rule registrations, not
mutable state captured by caller delegates. Callbacks must not retain recordings
or mutate policy during admission.

Component contracts must preserve the logical destination and the drawing
semantics they replace. The standard composer is available as
`DrawingPipelineBuilder2D.Standard`. Geometry, reference preparation, tracked
asynchronous upload, explicit transfer and drawing execute within the same common
run; admission never performs asynchronous preparation outside that run.

## Lifetime and compatibility

Finish all GPU and recorded-command use before disposing a renderer. Disposal closes
admission and retires recordings involving that renderer, then releases its argument tables and
assets; other renderers and history remain intact. Failed disposal can be retried.
Session disposal closes all bound owners; Reset clears retained assets but preserves
live bindings. A retained recording can contain repeated calls and distinct renderers linked by textures.
Each invocation captures its renderer's retained allocation and argument-table scope;
the shared graph still plans dependencies and barriers across those scopes.
A common recording is retired exactly once at the next participating renderer boundary
or disposal (retrying failed cleanup). Finish all use of that entire recording first;
retirement does not release another renderer's retained assets or independent recordings. Explicit `session.CreateBuilder()` plans
remain caller-owned and transient. Missing/foreign/closed sessions are rejected.
The internal command-specific template closes after admission; its frame/schema
wrappers are not public API. Cancellation, fault draining, culling, finite static
budgets and retryable retirement are provided by the common pipeline engine.
Caller code explicitly finishes/submits/waits its command buffer before retiring
the compiled plan and borrowed resources.

PipelineEffects uses the lower ImageEffects typed composition path. Arbitrary
callback effects and resource-manager/custom legacy strategies keep their explicit
`RenderGraphRenderer2D` compatibility adapter; they are not silently treated as
standard contract-based components. Common RenderGraph remains a separate concrete
resource author and does not gain Drawing2D input slots.

## Page-local argument budgets

Record analysis partitions commands against the enabled storage, texture, sampler
and combined binding limits. The ordinary reference, upload, transfer and draw
factories expand multi-page inputs into closed, page-scoped common subpipelines;
custom policies using these factories get the same bounded operations.

Each page packs references from its own table namespace and keeps shader-data
copy/table identity through the declared allocations. Aggregate resource joins
are not a single reference-registration operation. Execution dependencies,
all-terminal preparation joins, ownership and final culling remain common-engine
responsibilities. Only the first page applies the requested attachment load/clear;
later pages load the preserved target in painter order. Structural layer and
backdrop boundaries remain separate.

Expansion consumes the existing finite common stage/view budgets. It does not
raise device limits, hide undeclared registrations, or retain analysis between
admissions.

## Sessionで繰り返し記録する

同じRendererを`GraphicsPipelineSession.RecordAsync`へ渡すと、入力を毎回解析し、
互換なバッファ、ビュー、引数テーブルとネイティブ準備の保持参照を再利用する。
`AppendTo`による一回実行も引き続き利用できる。

```csharp
await using var session = new GraphicsPipelineSession(
    device, new GraphicsSessionLayoutBuilder().Build(), new());
using DrawingRenderer2D renderer =
    new StandardDrawingPipelineBuilder2D().Build(session);
// list、target、resourcesとcommandsの生成は省略する。
await session.RecordAsync(renderer,
    new DrawingRecording2D(list, target, resources), commands);
// 呼び出し側でFinish、Submit、GPU完了待機を行う。
// 全使用終了後にのみ次回の記録、ResetAsync、DisposeAsyncを行う。
```

Sessionは送信もGPU待機もしない。外部画像と`DrawingPipelineResources2D`は、
差し替え後の記録成功、ResetまたはSession破棄による保持参照の解放まで生かす。
失敗した命令を破棄し、安全な使用終了を保証してから`ResetAsync`で再開する。
Rendererは生成時のSessionに束縛され、別Sessionへの受付は拒否する。

### Texture-mediated renderer composition

Implement a common `IGraphicsPipelineDefinition<(DrawingRecording2D First,
DrawingRecording2D Second)>` whose `AppendTo` calls `first.AppendTo(builder,
input.First, token)` then `second.AppendTo(builder, input.Second, token)`.
Pass that definition to `session.RecordAsync(pair, (firstInput, secondInput), commands)`.
Both renderers must have been built with that same session.

Use a caller-owned intermediate texture with `RenderAttachment | Sampled` usage.
A's `DrawingTarget2D.Image` and B's `DrawingRecording2D` `imageInput` callback
must describe the same native texture and its **pre-recording** state/scope.
The builder canonicalizes that identity; do not create separate imported aliases or
supply A's future final state as B's initial state. B draws an `Image2D` using a
view of the intermediate. The graph orders A's attachment write before B's sampled
read and inserts the transition. On the next completed frame use `Sampled` /
`VertexShader | FragmentShader, ShaderRead` as the intermediate's initial state.

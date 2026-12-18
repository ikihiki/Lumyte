# Drawing2D pipeline renderers

## Caching completed items

`DrawingTileRasterizer2D` implements `IDrawingTileRasterizer2D` from `Lumyte.Graphics.Drawing2D`. Its `RenderAsync` method renders a scene in local pixel coordinates into an owned, sampleable texture. Run it serially on a worker. The supplied callback controls when each GPU submission can start. A simple item uses a single target. Dense paths use an internal scratch attachment and several clipped submissions, and the result becomes available when the entire image is ready.

Use [VirtualScroll](../../Core/Lumyte.Virtualization/README.md) to schedule immutable `DrawingScene2D` recordings and keep the returned images in a one- or two-dimensional ring. `DrawingImageCompositor2D.AppendImages` accepts multiple placements and clips in painter order. Pass a load target when drawing over existing content. Wait for GPU completion and release session views before destroying retired images. The [row readback test](../../../tests/Graphics/Lumyte.Graphics.Drawing.Conformance.Tests/Gpu/SceneRasterizationGpuTests.VirtualTile.cs) shows how the command and result lifetimes fit together.

## Scoped virtual viewports

A viewport is a scene-owned scope: ordinary siblings do not move with its camera.
Record content with the ordinary `Canvas2D`, then insert it through the viewport:

```csharp
using var scene = new DrawingScene2D();
scene.Insert(scene.Root, 0, background);
DrawingViewport2D viewport = scene.AddViewport(
    scene.Root, 1, new Rect2D(40, 80, 800, 600));
DrawingNodeId2D item = viewport.Insert(
    0, content, new Rect2D(0, 0, 100, 40));
viewport.SetWorldOffset(item, new DrawingOffset2D(1e12 + 20, 1e12));
viewport.SetCamera(new DrawingCamera2D(1e12, 1e12, 1));
scene.Insert(scene.Root, 2, foreground);
```

`background`, `content`, and `foreground` are pre-recorded `DrawList2D` values.
Bounds must conservatively contain the entire local drawing, including strokes;
omit bounds when unknown. The scene uses a BVH for bounded viewport queries,
while unknown bounds remain candidates. World-origin subtraction uses double
precision before conversion to local GPU coordinates.

Use the retained-scene `AppendTo` overload inside your common pipeline definition,
with a `scene.Borrow()` lease held through `await session.ExecuteAsync(...)`.
The existing session owns submission and GPU completion; no separate virtual
renderer or manual completion acknowledgment is needed. Ordinary command lists,
multiple viewports, and effects remain ordered in the same common pipeline.

`SetCamera` pans or zooms the contents. `SetBounds` resizes the frame without
recreating its contents; `scene.SetTransform(viewport.Node, transform)` positions
the entire frame. Nested viewports and non-leaf children inside a viewport are
not supported and are rejected before publication.

The standard retained session path preserves local geometry on camera pans.
Precision-dependent geometry may be regenerated when magnification increases.
Ownership clips and screen-dependent paint-graph masks use the compatible legacy
path and may recompile when the camera changes. The direct renderer also preserves
correct placement but does not promise the session path's geometry-upload reuse.

Offscreen nodes remain registered; their GPU storage can be evicted under the
session's resident-byte budget and prepared again later. `viewport.Remove(item)`
invalidates the element's renderer mappings automatically. Outstanding GPU use
must retire safely before physical storage is reclaimed. Scene snapshots remain
independent frozen recordings; they are not live viewport handles.

See [the scoped viewport decision](../../../docs/adr/graphics/GRAPHICS-0080-element-resident-virtual-viewport.md)
for lifecycle and API contracts.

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
policy and dedicated allocation data. Immediate command-list calls do not retain analysis. Every such call
snapshots and analyzes the new recording, declares a fresh common pipeline and
admits it to the receiving run. Ordinary `AppendTo` calls do not retain assets between runs. Use the session path
below to keep direct renderer-owned allocation capacity; command analysis
still runs at each admission.

`DrawingTarget2D` carries drawing geometry and a borrowed native destination with
its exact initial state/scope. Drawing services and sampled images remain borrowed
through GPU completion and plan disposal. Sampled images default to Sampled /
VertexShader | FragmentShader | ComputeShader ShaderRead; supply `imageInput` to describe their actual initial
state or substitute a descriptor-compatible native image.

## Custom component policies

```csharp
using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D()
    .Use(DrawingPipelineComponents2D.GpuScanline)
    .UsePreparedContent()
    .Build(session);
```

`UsePreparedContent()` adds an ordered selection rule for prepared packets
and distance-field images. Geometry outside this component's scope uses
the configured drawing policy. Choose `DrawingPipelineComponents2D.Standard`
in `Use` to switch the geometry renderer. Keep dynamic predicates uncached.
When all rules depend only on immutable content, `CacheComponentSelection()`
allows retained recordings to reuse the selection.

`DrawingImageCompositor2D.AppendImages` accepts a parent clip in target pixels.
It intersects that rectangle with each placement's clip without changing the
source texture coordinates. An empty intersection skips the image.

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

Await execution before disposing a renderer. Disposal closes
admission and retires recordings involving that renderer, then releases its dedicated allocations; other renderers and history remain intact. Failed disposal can be retried.
Session disposal closes all bound owners; Reset clears retained assets but preserves
live bindings. A retained recording can contain repeated calls and distinct renderers linked by textures.
Each invocation uses a distinct renderer-owned typed allocation arena;
the shared graph still plans dependencies and barriers across those scopes.
A common recording is retired exactly once at the next participating renderer boundary
or disposal (retrying failed cleanup). Await the entire shared execution first;
retirement does not release another renderer's retained assets or independent recordings. Explicit `session.CreateBuilder()` plans
remain caller-owned and transient. Missing/foreign/closed sessions are rejected.
The internal command-specific template closes after admission; its frame/schema
wrappers are not public API. Cancellation, fault draining, culling, finite static
budgets and retryable retirement are provided by the common pipeline engine.
ExecuteAsync owns commands through GPU completion before returning; borrowed
resources remain alive through their retained-reference lifetime.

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

同じRendererを`GraphicsPipelineSession.ExecuteAsync`へ渡すと、入力を毎回解析し、
Rendererが直接保有する型付きバッファ容量を使用する。view、引数テーブルと借用サービスの保持参照は毎回の記録が所有する。
`AppendTo`による一回実行も引き続き利用できる。

```csharp
await using var session = new GraphicsPipelineSession(
    device, new GraphicsSessionLayoutBuilder().Build(), new());
using DrawingRenderer2D renderer =
    new StandardDrawingPipelineBuilder2D().Build(session);
// list、target、resourcesの生成は省略する。
await session.ExecuteAsync(renderer,
    new DrawingRecording2D(list, target, resources));
// commandの生成、Finish、Submit、GPU完了待機はSessionが行う。
// await完了後に次回の実行、ResetAsync、DisposeAsyncを行える。
```

Sessionはcommand bufferとsubmissionを内部管理し、GPU完了まで待つ。外部画像と`DrawingPipelineResources2D`は、
差し替え後の記録成功、ResetまたはSession破棄による保持参照の解放まで生かす。
実行失敗後は`ResetAsync`で回復する。完了が不明な場合は内部handleを保持してdrainを再試行し、使用中の資産を解放しない。
Rendererは生成時のSessionに束縛され、別Sessionへの受付は拒否する。

### Effect-like renderer composition

Before, callers supplied a native intermediate, its view/sampler and matching initial
state to both `AppendTo` admissions. Use `AppendDrawing` to manage that handoff:

```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;

sealed class DrawingEffects(DrawingRenderer2D first, DrawingRenderer2D second,
    TextureDesc imageDescription, DrawingPipelineResources2D resources)
    : IGraphicsPipelineDefinition<(DrawList2D Commands, DrawingTarget2D Target)>
{
    public void AppendTo(GraphicsPipelineBuilder builder,
        (DrawList2D Commands, DrawingTarget2D Target) input,
        CancellationToken cancellationToken = default)
    {
        EffectImage image = builder.AppendDrawing(first, input.Commands,
            imageDescription, resources, cancellationToken: cancellationToken);
        EffectImage blurred = builder.AppendGaussianBlur(image, 3, 3);
        EffectImage output = builder.AppendDrawing(second, blurred,
            input.Target, resources, cancellationToken: cancellationToken);
    }
}
```

Build both renderers with the same session and record the shared definition with
`session.ExecuteAsync(definition, (list, finalTarget))`. It also works in
an explicitly transient `session.CreateBuilder()` plan. The existing
`AppendOpacity(image, 0.5f)` extension can replace blur. No intermediate native
texture, view, sampler, initial state or `imageInput` callback is supplied.

- `imageDescription` is a `TextureDesc`, not `DrawingTargetInfo2D`: positive dimensions,
  one mip/layer, `Rgba16Float`, and `RenderAttachment | Sampled` usage are required.
  Extra valid usage flags are preserved. The managed image is cleared to transparent,
  with bounds `(0, 0, width, height)`, pixel scale one, and display-linear premultiplied
  values. Flat and layered command lists have overloads.
- The image overload accepts only same-graph sampled display-linear premultiplied
  `Rgba16Float` images matching their positive bounds. It draws the whole input
  source-over at those **physical pixel bounds**, clipped to the final target's
  `PixelOrigin` and dimensions, without stretching, tone mapping, or multiplying
  alpha again. `PixelScale` does not rescale an already-rasterized input. Blur's
  expanded bounds and nonzero origins remain meaningful.
- The final `DrawingTarget2D` remains a caller-owned native `Rgba16Float` attachment;
  its load/clear operation and pre-recording external state still apply. Returned
  `EffectImage` bounds describe the entire target. Add `Sampled` usage if this output
  will feed another effect. In-place sampling of the destination is rejected.
- Selection sees one `DrawEffectImageCommand2D` for the image overload. Its ordinary
  selected preparation, reference, upload, transfer and draw stages use logical links;
  there is no fake GPU view, host rasterization or separately executed pipeline.
- Managed images belong to the producing renderer's direct data owner. Child views
  and argument tables belong to the current shared recording and are rebuilt, not
  matched against previous records. Effect-created images outside a renderer still
  belong to the receiving pipeline. B's dedicated buffers remain independent when A
  is disposed. A shared recording must be
  fully unused before either participant is retired. Unconsumed managed drawing is
  culled, and declaration never allocates native resources.

The returned handles are local to one receiving builder, not reusable frame objects.
Invalid descriptors, foreign graphs/sessions, closed owners, color-semantic mismatch
and source/destination aliasing are rejected before facade declarations. Discard the
builder after command analysis or custom-composer failure. Low-level `AppendTo` and
explicit caller-owned texture composition remain available for native interop.

## Retained packet and coverage storage

`PreparedContent` preserves painter order. Page instancing requires ordered
instance blending and non-uniform texture and sampler indexing. Eligible runs
of at least eight distance-image packets use a compact rectangle stream when
the device can also bind four buffers and the group's textures and samplers.
Without these guarantees the renderer draws pages or individual records.
The ordinary page streams are prepared on demand for incompatible or unbatched
content. The renderer can release those streams after promotion once prior work
finishes. The component selected in the builder handles unsupported commands.

Each group binds rectangle records, a texture and sampler table, placements and
ordered references. The renderer owns a shared six-index quad. A group can
reserve up to 25% extra records and placements within device and memory limits.
After the previous execution completes, a removed packet's interval can serve
a new packet. A new packet object identifies the replacement. An addition using
already bound images can fill a contiguous gap with one partial upload.
Other additions can use ordinary pages or a rebuilt group. An exactly
representable common translation of a retained sequence updates the draw
arguments. Other transforms, clip changes and reordering use the placement
and visibility streams.

Device and staging pages are allocated separately by transfer type. A completed
immutable upload returns its staging range. Several writes can share a mapping,
and adjacent free intervals coalesce. Each arena keeps at most one empty standard
page. Oversized empty pages are released. The mutable placement and visibility
buffers keep their own staging capacity.

`CreateGpuScanline(maxCachedCoverageBytes)` shares the optional budget across
fill masks, dispatch storage and stroke masks. The renderer packs fill metadata
into shared upload ranges and releases them after successful publication.
A prepared GPU patch stroke can cache the count of covered samples on the
local 4×4 grid in one R8 texel. A one-pixel margin preserves fractional camera
sampling at region edges. The local clip and shape belong to the prepared
asset. The renderer uses scratch storage on a miss or when the budget is zero.
A scene using the caller's target allocates no private capture or readback image.

## Renderer-owned capacity

A renderer holds its own data references. Each ordered invocation has a separate
allocator owner, with typed buffer lanes for element type, memory purpose, allowed
operations, and shader-data ABI artifact. There is no renderer command/graph SHA,
full declaration signature, descriptor dictionary, or inter-record table/view cache.
Policy/order changes regenerate all declarations and initialize current content;
compatible physical capacity does not imply preserved content or a reused graph.

Raw and generated buffers keep high-water capacity through
`1 -> N -> smaller` requests. Growth replaces the physical allocation after all
prior GPU and command use is complete. Reference-bearing buffers expose only
the active range. Dependency tracking ignores stale references beyond it. Image
extents/format/mips/layers/usage must match their physical allocation requirements,
so changing them recreates that image rather than finding an old cached descriptor.
Unused dedicated capacity remains budgeted until Reset or renderer disposal.
Invocation owners, typed lanes and allocation-position metadata are reserved before
retention, including empty/culled work. The live binding metadata remains reserved
through Reset until renderer/session disposal. Reset drops high-water list backing
arrays as their metadata reservations are returned. Fresh recording resources also
reserve budget before native creation and retain it across failed cleanup.

Native buffer `Count` can therefore exceed the current logical request. Builtin
uploads, copies, registrations and barriers use the declared requested range, not
that capacity. Physical buffer owners retain conservative source access scopes for
unused tails when later requests grow again. Custom components must obey their
current typed resource/range contracts and initialize scratch content every run.

Only lifecycle registration and resident-budget reservation are shared with the
session. Failed releases remain retryable; Reset frees dedicated state while keeping
live session bindings. Per-record view/table/service ownership is retired before
reusing or releasing dedicated backing allocations. Renderer-internal effect shaders
without borrowed native modules are freshly prepared, not matched by a signature.

Independent generic Template sessions and effects declared **outside** a renderer
retain their existing 16-byte signature caches (assets, views, native preparation,
and tables), including generic compatibility/collision rules. Thus the middle
`AppendOpacity`/`AppendGaussianBlur` in a facade chain still uses the generic effect
path; the surrounding renderer allocations do not. Current-run typed contract
checks and reference/sampler deduplication also remain; they are not inter-record
renderer asset matching. The public Build(session), AppendDrawing and AppendTo APIs
are unchanged.

## Revision-driven retained scene uploads

Previously, passing a new `DrawList2D` each frame re-analyzed and uploaded every page.
That immediate-mode API remains unchanged. To retain node analysis and geometry,
keep a `DrawingScene2D` and pass its guarded read lease inside a common definition:

```csharp
sealed class RetainedDrawing(DrawingRenderer2D renderer,
    DrawingPipelineResources2D resources)
    : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
{
    public void AppendTo(GraphicsPipelineBuilder builder,
        (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input,
        CancellationToken cancellationToken = default)
        => renderer.AppendTo(builder, input.Scene, input.Target, resources,
            cancellationToken);
}

// scene.Insert / ReplaceContent / SetTransform / SetClip modify stable nodes.
using DrawingSceneReadLease2D lease = scene.Borrow();
await session.ExecuteAsync(definition, (lease, target)); // GPU完了、内部handle解放、保持内容の確定まで待つ。
```

Keep the lease alive through awaited execution. The session creates/records/finishes/
submits/waits and cleans up its own command buffer and submission. Retained revisions
become clean automatically only after successful GPU completion; no public
CompleteRetained or Record/RecordAsync API remains. Cancellation before submission
prevents GPU work. After submission, execution drains without cancellation, commits
successfully executed content, cleans handles, then propagates cancellation. A wait
failure with uncertain completion retains handles and storage for asynchronous
ResetAsync/DisposeAsync retry; synchronous plan disposal refuses pending work.
Session admission stays busy through GPU wait and cleanup. Reset invalidates content
and forces a full upload next time.
Unused managed outputs remain cullable; completion never commits pages whose
preparation was culled, so a later visible revision still uploads its data.

Stable node identities own independent page arenas. Content/property revisions
select changed nodes without serializing unchanged arrays or hashing their contents.
Unchanged successfully executed nodes upload/copy no geometry and rewrite no argument slots.
A changed node rebuilds and transfers its pages; this is **node/page granularity**,
not a per-command or byte-minimal edit algorithm. Reordering unchanged nodes changes
draw order without geometry transfers; removing nodes releases their storage.
Growth can replace backing buffers. The renderer initializes the active range of
new or reset buffers before use. Root/uniform/driver uploads and other immediate/effect stages are
separate: zero geometry transfers is not a promise of zero whole-pipeline work.

Retained native argument pages own raw registrations. Each execution receives fresh
scoped references and dependency metadata. Only changed resources, offsets, counts,
access or ABI rewrite explicit slots. Immutable table capacities can rebuild an
affected page; fixed slot numbers do not promise an unchanged device address after
buffer reallocation. This is direct ownership, not a graph-signature cache.
Snapshots, slot metadata, native pages and preparation are charged to the shared
session budget and released with the renderer (retryable after cleanup failure).

For a managed intermediate, use
`builder.AppendDrawing(renderer, lease, imageDescription, resources)` to obtain an
`EffectImage`, then call `AppendGaussianBlur`/`AppendOpacity` and the existing image
`AppendDrawing` overload. Descriptor and image semantics match the immediate facade.
No native intermediate/view/sampler is required. The retained overload currently
supports standard drawing components, scene transforms/clips and session
`ExecuteAsync` only; custom selection policies and explicit transient builders reject
it. Immediate flat/layered/custom-policy APIs remain available and fully upload.
Sampled scene images use their original borrowed views and must begin in Sampled /
ShaderRead state; keep images/samplers and drawing services alive through GPU use and
retained-reference release. Generic non-renderer caches remain unchanged.

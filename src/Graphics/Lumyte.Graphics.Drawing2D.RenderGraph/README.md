# Drawing2D pipeline renderers

Build a processing policy once; supply commands at each admission:

```csharp
using DrawingRenderer2D renderer =
    new StandardDrawingPipelineBuilder2D().Build(device.Caps);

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
admits it to the receiving run. There is no inter-frame cache or pool.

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
using DrawingRenderer2D custom = builder.Build(device.Caps);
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

Disposing a renderer closes future admissions without invalidating admitted work.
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

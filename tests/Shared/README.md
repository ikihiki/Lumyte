# CPU 2D contract tests

Fake2D is a test-only DrawingCanvas2D spy in the non-test library project
`tests/Lumyte.Tests.Fake2D/Lumyte.Tests.Fake2D.csproj`. Map session, SVG and UI
application test projects reference this assembly rather than compiling linked
copies. Its only direct product reference is `Lumyte.Graphics.Drawing2D`; it does
not reference Drawing2D.RenderGraph, Pipelines, a GPU backend or a sample host.
It records immutable Drawing2D commands, including explicit opacity/blend group boundaries. It does not
rasterize, run shaders, create a native device, or manufacture pixel values.

Upper-layer tests assert the contract sent to Drawing2D: geometry and contours,
paint graphs, painter order, transforms, clips, image source regions, group
opacity and blend modes. Drawing2D/Hosting GPU suites own rasterization and
compositor pixel conformance. Fake3D recording devices are used only where atlas or
presenter ownership needs a managed submission, not to claim rendered pixels.

Fake2D.Describe preserves exact geometry and clip metadata by default. The
hosted-UI equivalence check explicitly normalizes canonical axis-aligned
rectangle intersections. Unsupported clip shapes fail that comparison instead
of being silently approximated by bounding boxes. Mutation tests verify that
paint, geometry, placement, clipping and painter-order changes are observable.

## Fixed Map contracts

MapVisualCommandSnapshots compares full command descriptions with fixtures
under tests/Maps/Lumyte.Maps.Tests/Fixtures/Fake2D. Missing fixtures fail
normal tests; no test silently accepts or regenerates expectations.

For an intentional contract update, run the CPU suite with
LUMYTE_UPDATE_FAKE2D=1, inspect the generated *.verified.json.gz files in the test
output's Fixtures/Fake2D directory, and copy reviewed fixtures back to the source
fixture directory. Unset the variable and rerun before accepting the update.
Do not use generated snapshots as proof of pixel correctness. Keep explicit
independent geometry/paint assertions alongside them and verify pixel behavior
in the lower Drawing2D suites.

SVG tests check parsing/lowering, root viewport clipping, caller transforms and
state restoration directly with independent expected values. Hosted UI tests
compare ordinary and retained command streams across frame mutations. Atlas
texel decoding/ownership and physical presentation benchmarks remain separate
contracts rather than fake pixel checks.

Expectations are standard gzip-compressed JSON, one file per scenario. Each
array element contains a complete frame's ordered command descriptions; no
geometry or paint data is dropped. Inspect with `gzip -dc <fixture>`. Normal tests
check both each frame and the final frame count, so omitted iterations cannot
silently leave unused expected frames.

## Host and render-graph dependencies

The test spy's dependency boundary is narrower than that of the subjects under
test. `Lumyte.Maps` and `Lumyte.Graphics.Svg` use Drawing2D directly. The merged
`Lumyte.Maps.Tests` project references Fake2D and abstraction-only Fake3D,
not Drawing2D.RenderGraph. Map scene/component builder and graph canvas tests
live in Graphics.Drawing.Conformance.Tests, alongside the GPU conformance suite.
Maps.UI's virtual image worker also uses Drawing2D directly.

`Lumyte.UI.Application` owns presentation and image-layer composition.
`UiImageLayerRenderer` prepares ordinary retained segments with `Renderer2D` and
image batches with `DirectDrawingImageCompositor2D`, then records them in painter
order into one direct command buffer. Its queue tracker distinguishes rejected,
uncertain and accepted submissions without a Graphics.Pipelines session.
Image pins and argument bindings remain alive until confirmed completion or
explicit device retirement. No fake device execution is pixel evidence.

The application still references `Resources.Graphics` for optional
`GraphicsResourceRuntime` recovery. That resource subsystem retains a transitive
RenderGraph dependency; it is separate from image-layer composition. Explicit
RenderTargetBinding2D/DrawingTargetInfo2D admission tests remain Integration tests.

UI application tests have no direct ProjectReference to Graphics.Pipelines,
Graphics.Wgpu or Documentation.Runner. Wgpu was unused. Profiling tests
exercise the observer declared in `docs/features/ui/capture-diagnostics.md`;
the CPU project compiles only that declaration through the existing
Documentation.Declarations.targets/compiler tool, rather than referencing the
entire runnable sample host. Neither Wgpu nor Documentation.Runner is needed
in the restored dependency graph. Drawing2D.RenderGraph and Graphics.Pipelines
remain transitive host implementation dependencies; Fake2D does not conceal or emulate them.

## Abstraction-only device observations

`tests/Lumyte.Tests.Fake3D` implements managed graphics recording with only an
Abstractions project reference. Map, virtual-image and conformance tests use it
instead of the benchmark device. Existing benchmarks keep their original helper.
Fake2D exposes test-only immutable scene observations, so Map tests do not need
friend access to Drawing2D internals. Coverage-plan and dispatch-capacity tests
live in Graphics.Drawing2D.Tests; native pixel assertions remain in GPU suites.

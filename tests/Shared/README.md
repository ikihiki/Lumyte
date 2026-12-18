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
compositor pixel conformance. CPU graphics devices are used only where atlas or
presenter ownership needs a managed submission, not to claim rendered pixels.

Fake2D.Describe preserves exact geometry and clip metadata by default. The
hosted-UI equivalence check explicitly normalizes canonical axis-aligned
rectangle intersections. Unsupported clip shapes fail that comparison instead
of being silently approximated by bounding boxes. Mutation tests verify that
paint, geometry, placement, clipping and painter-order changes are observable.

## Fixed Map contracts

MapVisualCommandSnapshots compares full command descriptions with fixtures
under tests/Maps/Lumyte.Maps.Session.Tests/Fixtures/Fake2D. Missing fixtures fail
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
test. `Lumyte.Maps` and `Lumyte.Graphics.Svg` use Drawing2D directly. Map session
tests also cover `Lumyte.Maps.UI`, whose `MapTileLayer` creates a
`DrawingPipelineBuilder2D`, and scene/component builder tests exercise actual
render-graph submission. Their Drawing2D.RenderGraph reference is not required
by Fake2D.

`Lumyte.UI.Application` owns presentation and image-layer composition.
`UiImageLayerRenderer` builds the 2D pipeline and appends `DrawingTarget2D` work;
UI tests also exercise RenderTargetBinding2D/DrawingTargetInfo2D palette
admission. These contracts require Drawing2D.RenderGraph, not only the command
model in Drawing2D. Frame lifetime and preview submission tests use
Graphics.Pipelines through the host's transitive references. Removing a direct
test ProjectReference does not remove that production dependency.

UI application tests have no direct ProjectReference to Graphics.Pipelines,
Graphics.Wgpu or Documentation.Runner. Wgpu was unused. Profiling tests
exercise the observer declared in `docs/features/ui/capture-diagnostics.md`;
the CPU project compiles only that declaration through the existing
Documentation.Declarations.targets/compiler tool, rather than referencing the
entire runnable sample host. Neither Wgpu nor Documentation.Runner is needed
in the restored dependency graph. Drawing2D.RenderGraph and Graphics.Pipelines
remain transitive host implementation dependencies; Fake2D does not conceal or emulate them.

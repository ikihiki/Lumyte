# UI test dependency boundaries

CPU tests exercise managed values, recording contracts, layout, registration and
input logic. Integration tests own application lifecycles using Headless, native
text layout and sample/helper process integration. Shared files are compiled into
both lanes, so fixtures requiring an integration dependency belong under
`Integration/`, not `Shared/`.

- Application presenter ownership tests use the abstraction-only `Tests.Fake3D`
  recorder instead of `Graphics.BenchmarkDevice`. It does not execute shaders or
  verify pixels.
- Chart and retained drawing contracts use `Tests.Fake2D` and its public
  `ObservedCommands()` interface, not Drawing2D's internal command storage.
- Headless, explicit Drawing2D.RenderGraph and native Parley references are
  conditional on the Integration category. Passive navigation registration and
  schema validation remain CPU tests.
- Automation compiles the managed automation-host documentation declaration
  without referencing the complete Documentation Runner. A test-local screenshot
  host supplies predetermined bytes only to verify optional screenshot routing;
  it is not evidence of GPU rendering.
- WebView protocol and recording tests remain CPU tests. Headless window/host
  cases and building/staging the Runner helper belong to Integration.
- Benchmark catalog discovery remains CPU-only because reading its metadata does
  not initialize a native backend. Benchmark tests intentionally reference the
  benchmark assemblies they inspect.

These rules remove unnecessary direct test references. They do not make every UI
CPU project's transitive closure graph-free: the production `UI.Application`
assembly still references the optional graphics resource runtime through
`Resources.Graphics`, which itself references RenderGraph. Image-layer
composition no longer uses that graph: it records retained Draw2D segments and
direct image batches into one command buffer. Tests of the complete application
assembly still inherit its separate resource-runtime dependency.

Run `python3 -m unittest tools/ci/test_ui_test_boundaries.py` to check the direct
reference, fixture and fake-device boundaries.

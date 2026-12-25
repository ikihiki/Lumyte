# UI test dependency boundaries

CPU tests exercise managed values, recording contracts, layout, registration and
input logic. Integration tests own native backend adapters, shared-memory/helper process
connections and three representative application happy paths. Application
lifecycles, dispatch, navigation, input and failure/retirement contracts run on
CPU with fake platform/input/drawing/text services. Shared fixtures depend on contracts and injected factories. Native-only factory
setup stays in `Integration/` or `Gpu/`, never in `Shared/`.

- Application presenter ownership tests use the abstraction-only `Tests.Fake3D`
  recorder instead of `Graphics.BenchmarkDevice`. It does not execute shaders or
  verify pixels.
- Chart and retained drawing contracts use `Tests.Fake2D` and its public
  `ObservedCommands()` interface, not Drawing2D's internal command storage.
- Headless is a managed virtual driver: it never creates an OS window or GPU
  device, so it is usable by CPU fixtures. FakeInput, Fake3D and deterministic
  text layouts exercise contracts above hardware abstractions. Native Parley
  construction and explicit graph test references remain outside the UI CPU
  inputs.
- Automation compiles the managed automation-host documentation declaration
  without referencing the complete Documentation Runner. A test-local screenshot
  host supplies predetermined bytes only to verify optional screenshot routing;
  it is not evidence of GPU rendering.
- WebView fake-host input/focus/viewport tests are CPU tests. The CEF application
  adapter, shared-memory ABI and Helper process staging remain Integration.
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

Run `dotnet test modules/build/tests/Lumyte.Build.ArchitectureTests -c Release` to check the direct
reference, fixture and fake-device boundaries.

## Input acquisition and CPU ownership

`Tests.FakeInput` supplies normalized ordered acquisition, never OS input or IME.
The window-mapping fixture delegates to it without putting platform dependencies
into the common fake. Six input-only files no longer live in UI end-to-end tests:

- Ordering, clock advancement, virtualization, scoped actions and inspection live
  in `Input.Advanced.Tests/Cpu`. Their production state-processing assertions are
  unchanged.
- Managed buffered acquisition lives in `Platform.Input.Tests`, compiling the
  actual shared platform buffer against fake window state. The buffer itself is
  not replaced with a fake.

Settings persistence and native backend connections remain Integration. Headless
application lifecycle and navigation use actual managed application code against
fake hardware services; threads or asynchronous scheduling alone do not make a
test Integration. Text input connection tests use a fixed-width layout fake,
while Parley shaping/range/drawing tests retain the real native provider.
The three application happy paths exercise startup, animation/recording and
shutdown without repeating the detailed failure matrix in Integration.

## Managed adapters and metadata

`UI.EndToEnd.Tests` is now a CPU project despite its historical name. It compiles
the actual managed `contracts.md` sample declarations, not Documentation Runner.
The graph adapter is a CPU test subject using a recording device; window routing
uses TestPlatform and FakeInput. Only this adapter fixture references graph APIs.

`UI.PublicApi.Tests` inspects exported metadata, including optional backend
assemblies, without constructing a Parley engine or a native graphics device.
Those references do not belong to the ordinary application fixtures.

The diagnostic text-editing client injects an in-memory HTTP handler in CPU.
Its optional real video capture has a separate GPU entry point: only that factory
constructs a real Parley provider and Vulkan device. The shared transport fixture
accepts a capture scope without importing either native implementation.

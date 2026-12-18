# Fake3D

`Fake3D` is a managed recording `IGraphicDevice`, not a GPU emulator. This
non-test helper project references only `Lumyte.Graphics.Abstractions`.
It does not reference Hosting, Shared, Drawing2D, RenderGraph, a native backend,
or the benchmark device project.

The recording implementation is derived from the existing benchmark CPU device,
with host ownership and compiled-layout reflection dependencies removed.
Benchmarks keep their existing implementation and behavior.

Use `Lumyte.Tests.Graphics.Fake3D` for buffer/texture/atlas registration,
command recording, managed transfer bytes, resource ownership, submission
boundaries and counters. Pair it with Fake2D when testing upper-layer drawing
contracts. Counts and checksums describe recorded operations, never native GPU
work or rendered pixels.

Shader data uses C# transfer size and logical type name. Layout matches are
restricted to this fake's corresponding generic recording layout; they do not
prove compatibility with a real compiled shader schema. Resource references
are checked through public argument-table metadata and element access, without
friend access to Abstractions internals.

Texture rasterization, shader execution, texture-to-buffer readback and GPU
semaphore scheduling are unsupported. The optional semaphore mode records
ownership only. Test actual pixels, queue scheduling and driver behavior in
the GPU suites.

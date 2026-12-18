# Drawing conformance

This suite owns rasterizer, spatial filtering, coverage cache,
instancing, progressive preparation and submission/pixel checks formerly mixed
into Maps.Session tests. Legacy fixture names and namespaces are retained to
keep the relocation separate from changes to their GPU assertions.

The category projects import test-free fixtures from Maps.Tests.Shared.
Graph-specific and GPU implementation helpers live in this project's Shared directory.
Coverage-plan and wave-capacity unit tests live in Graphics.Drawing2D.Tests.
Managed device tests use abstraction-only Fake3D rather than BenchmarkDevice.
The CPU project additionally owns graph canvas admission, component-builder
and retained graph-session tests relocated out of Maps.Tests. Backend
factories and GPU-specific helpers are compiled only from this project's Gpu
directory. Map policy, source, label placement, sprite selection, geometry and
paint lowering are verified by the CPU Maps.Tests suite with Fake2D.

The suite is a Linux/Vulkan GPU CI root, preserving the original backend traits
and capability gates. It does not turn renderer behavior into fake pixels.
Run it through TestGpu or the published Gpu category runner. Explicit hardware
requirements remain explicit; software-GPU execution does not prove physical
adapter timing or presentation.

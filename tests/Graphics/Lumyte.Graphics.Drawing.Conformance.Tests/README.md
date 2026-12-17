# Drawing GPU conformance

This GPU-only suite owns rasterizer, spatial filtering, coverage cache,
instancing, progressive preparation and submission/pixel checks formerly mixed
into Maps.Session tests. Legacy fixture names and namespaces are retained to
keep the relocation separate from changes to their GPU assertions.

The project imports test-free fixtures from Maps.Session.Shared. Backend
factories and GPU-specific helpers are compiled only from this project's Gpu
directory. Map policy, source, label placement, sprite selection, geometry and
paint lowering are verified by the CPU Maps.Session suite with Fake2D.

The suite is a Linux/Vulkan GPU CI root, preserving the original backend traits
and capability gates. It does not turn renderer behavior into fake pixels.
Run it through TestGpu or the published Gpu category runner. Explicit hardware
requirements remain explicit; software-GPU execution does not prove physical
adapter timing or presentation.

# Packed and sparse retained scanline coverage

The opt-in local coverage cache keeps the existing sixteen coverage samples per
pixel. Two adjacent pixel masks share one `uint32`; each shape and each row owns
whole words, including an unused high half for odd widths. A compact shape header
selects either dense packed rows or an 8×8 tile map. Empty and Full tiles have no
pixel payload. Edge tiles retain the original sixteen-bit mask for every pixel.
Dense packing is selected when a tile map and edge payload would cost more.

The CPU classifies only regions without a geometry boundary. Segment bounds use a
conservative numerical guard, tiles crossing a rectangular clip remain Edge, and
extreme coordinates use dense packing. Winding or parity classifies the remaining
constant tiles. The GPU still performs the original sixteen-sample computation on
all stored masks. This is not a reduction to an eight-bit coverage count.

The cache remains optional, bounded by the existing maximum 64 MiB component
budget, and also charged to session residency. The charge includes GPU mask and
metadata storage, the metadata upload buffer, retained CPU metadata and argument
table bookkeeping. A failed optional reservation discards the CPU layout and uses
scratch rendering. CPU and GPU coverage retire with their prepared asset. Cache
Ready becomes visible only after completed GPU submission. Painter order, stroke
interleaving, fallback selection and canonical placement are unchanged.

The JSONL cache diagnostic now includes densePackedBytes (the equivalent dense
sixteen-bit payload), emptyTiles, fullTiles, edgeTiles, denseShapes, and current
admission planningMilliseconds in addition to maskBytes, cacheHits and dispatches.
A batch containing only implicit constant tiles records metadata copy and resolve
without a compute dispatch. Screen resolve tiling remains a separate option.

Validation includes scalar checks of every implicit pixel for holes, self
intersections, both fill rules, fractional clips and shifts, boundaries within one
ULP of tile edges, almost-horizontal edges, extreme coordinates, odd widths and
partial tiles. Direct3D12 and Wgpu compare exact output bytes against the original
scratch path, including transformed presentation, replacement and completed-cache
reuse. Residency tests use boundary-dense content to retain meaningful eviction
pressure after compression.

The replacement regression also exposed an existing internal preparation bug:
`PrepareSceneAsync` rewrote the upload buffer but did not mark Frame data pending
again when allocation capacity was reused. Successful Frame preparation now sets
`_dataPending = true`. The ordinary retained Map path replaced the whole asset on
content invalidation, so this was observed when directly reusing one internal
renderer. The test deliberately retains that same-renderer replacement case.

Local validation artifacts are under
`C:/src/Lumyte/artifacts/map-scanline-packed-20261212/`. These checks establish
correctness; they do not establish an application performance improvement. Map
frame time, cache residency, generation dispatches and classification cost must be
measured on the same scene and camera sequence after integration.

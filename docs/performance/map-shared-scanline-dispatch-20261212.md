# Shared dispatch for pending retained scanline masks

Only unfinished persistent mask batches participate. Completed mask hits need no
coverage work; assets using the shared scratch allocation retain their existing
per-batch dispatch path because those outputs alias. This stage therefore targets
cold preparation, newly visible content and invalidated masks, not already-warm
panning.

A bounded wave registers every participating Frame, Geometry and Coverage range
in one reusable argument table. Each 64-byte shader-data packet contains references
from that same table plus its original row-group descriptor and cumulative task
end. The GPU selects the owning packet and existing row task. Groups with the same
power-of-two crossing capacity share one dispatch, preserving the kernel's uniform
barrier structure. The packet's MaximumPrimitives field carries its cumulative end;
the dispatch root carries the actual common padded size.

The graph adds an explicit preparation-pass dependency before ordered scanline
composition. It copies Frame/geometry/metadata and packet data, generates disjoint
asset-owned outputs, then executes the original fill/stroke/resolve order. A batch
can skip repeated generation within that exact command buffer. It becomes a cache
hit only after completed GPU submission. Cancellation or failed admission clears
the wave and retires affected assets through the existing owner contract.

Wave tables and upload/device packet buffers retain their allocated capacity for
reuse. All asset slots, including unused tails from a larger previous wave, are
released after GPU completion. The packet reference exposes exactly the current
logical count, so unused packet capacity can keep old bytes without traversing old
references. Warm frames create no wave resources. Pool capacity, CPU bookkeeping
and tables are charged while retained, within both the component's optional 64 MiB
limit and session residency. Mandatory-budget retry also releases the idle pool.
If optional budget reservation, range alignment or binding limits cannot admit a wave, the original
per-asset path remains available. The pool has at most 32 waves, each at most 16
batches, further reduced by the backend's actual limits.

Cache JSONL diagnostics add sharedDispatches, sharedBatches,
sharedPacketUploadBytes, wavePoolBytes and wavePoolCount. Packet upload bytes count
only the used 64-byte records, not buffer capacity. Barrier counts and individual
barrier GPU costs were not measured.

Validation covers raw Direct3D12 and Wgpu exact pixels with multiple waves,
multiple crossing buckets, holes, translucent overlapping content and interleaved
strokes. It checks pool reuse for different assets, cold/hot generations, optional
budget fallback, cancellation rollback, same-command compute suppression and
uncompleted cross-command regeneration. A separate one-fill/one-bucket variant
runs the actual renderer through ValidationDevice and compares with a raw reference
renderer, verifying large-to-small packet/slot reuse on both backends.

The latter deliberately isolates lifetime validation. Existing whole-buffer hazard
tracking cannot express disjoint row writes in different buckets, and legacy
within-pass ordered attachment writes also trigger conservative diagnostics. The
multi-bucket/stroke parity checks do not claim to pass that full validation path.
Coverage read scopes now include vertex and fragment stages to match their shared
root-argument declaration, although the vertex shader does not load the mask.
Frame, geometry, metadata and packet staging copies explicitly publish HostWrite
before CopyRead, matching the existing typed-stream upload contract; no new
compute-to-compute UAV barriers were added between independent buckets.

Local test artifacts are under
`C:/src/Lumyte/artifacts/map-scanline-packed-20261212/`. Application measurements
must distinguish dispatch reduction on cold frames from the unchanged warm-cache
path and report the additional packet upload cost.

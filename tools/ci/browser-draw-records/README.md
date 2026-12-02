# Bounded browser draw records

Run one unchanged normal case, then one sequential case with an explicit
LUMYTE_BROWSER_DRAW_TRACE=1 observer. Keep the original application payload,
Chrome version, pixels, screenshot requests and deadlines. The verifier adds only
the gated pre-navigation installation; test_scope.py reconstructs the original
verifier and requires its exact SHA256. This is a limited static payload consumer,
not a same-run normal prebuilt-consumer verification or an application rebuild.

The observer records existing draw/dispatch API counts, bounded operation order,
command-buffer and pipeline IDs, shader-module IDs and bounded asynchronous WGSL
SHA256 hashes. It adds no GPU operations, submissions, waits, buffer reads or raw
shader exports. It does not record DeviceBounds or paint closure size. A hash
identifies a shader module but is not yet a source-variant name or CPU-cost value.
Indirect and bundle-internal work, missing hooks and hash limits remain unknown.

All records use a strict recursive public projector before entering the existing
bounded flight-recorder history. Raw shader source, labels, descriptors, buffer
contents and native profile files are not exported. The workflow has no native
sampler, privilege probe or kernel-policy edits. An original application failure
remains a failure, even if draw evidence is retained.

A PNG19 context is not a UI frame ID. Analyze submit order, existing GPU-call
brackets and managed frame stages before associating submissions with frames.
Every emitted frame value starts UNKNOWN. Repeated methodCounts, operations and
omitted counters are command-buffer totals repeated in chunks: count them once
per command buffer per submission, not once per chunk. The analyzer combines row
orders and marks missing parts or unsupported hooks as lower-bound observations.

    node tools/ci/browser-draw-records/analyze.mjs path/to/manifest.json output.json

A successful job means both original cases passed and operation evidence appeared
in PNG19 context. It does not establish full coverage, exact historical frame
identity, a named shader variant, a performance improvement or the timeout cause.

# MapLibre style branch and current drawing integration

This integration preserves the MapLibre style branch while adopting main's
session-owned drawing, tile-local preparation and text atlas infrastructure.
It does not declare the remaining MapLibre functional scope complete.

## Recording paths

`MapSession.Record` selects the reusable tile-local recorder only when every
layer satisfies `PlainLayer` and each catalog satisfies `PlainPlacement`.
Dynamic paint, transforms, image catalogs, extended collision/orientation
policies and layer composition retain the style-aware recorder and its
preflight validation. The static path retains main's geometry identity,
recording-cost cache, collision index and asynchronous content publication.
New policy fields must be excluded from the static whitelist unless that
recorder implements them; never ignore an unsupported field in a cache hit.

Explicit OpenMapTiles schemas retain their layer restrictions. Generic bounded
MVT input retains arbitrary source-layer names and validates each feature's
geometry type, rather than inferring its type from the layer name. Background
passes are independent of tile source-layer schemas.

## Drawing metadata

Pipeline modes 8 and 9 retain the leaf/stroke specializations from main; mode 10
is the glyph specialization and 11 is the distance-field rectangle batch.
The small/medium general basic evaluators use modes 12 and 13. Both RenderGraph
layout/recording and immediate/retained preparation allocate and fill matching
basic metadata. Leaf/stroke selection precedes general evaluator specialization.

Distance-field contour/outset uses instruction `D.Z`; sampling flags retain
main's numeric `D.W` encoding. Explicit feather uses `C.Z`, transferred without
ABI growth through the compact image record's `Reserved1` bits. Thus feather
cannot corrupt coverage-channel or bound-sampler flags. Generic and fixed-record
shaders consume the same fields. The physical 96/128-byte records are unchanged.

## Verification

The integration with main `f06549cb9384fc6472c3fe9a5fe59c3c8a7a7ee2`
was verified locally through the official build runner:

- CPU: Drawing2D 604, Maps Session 1,803, Maps 384 and Maps UI 15 passed
  (2,806 total; no failures or skips).
- Native integration: Graphics Text Parley 163 and Maps Text Parley 5 passed
  (168 total; no failures or skips).
- Maps Session GPU: 144 passed using Linux software Vulkan; 22 Direct3D 12
  Windows-only cases skipped, with no failures. These exclusions are explicitly
  marked `requiresDirect3D12: true` and were not validated on Windows.

The layer-opacity GPU helper executes through its renderer-bound pipeline
session before readback, matching main's session ownership contract. Earlier
integration build/test failures were fixed before these final full-suite runs.
Exact MapLibre pixel parity and comprehensive remaining functionality are not
claimed. Browser and Windows backend validation were not performed in this
conflict-resolution pass.

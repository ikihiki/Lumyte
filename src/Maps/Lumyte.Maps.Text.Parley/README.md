# Optional MapLibre text preparation with Parley

This adapter uses Lumyte's own Parley/Skrifa vector-outline engine, not a MapLibre renderer. Reference this optional project only when native/Parley preparation is needed; the core Maps project has no new native dependency.

Before parsing/recording a style:

1. Create a caller-owned ParleyTextEngine2D and explicitly register licensed font bytes using AddFont. No operating-system font discovery or network fetch occurs here.
2. Map exact MapLibre font-stack names to the returned registered family names.
3. Call MapLibreParleyText.Prepare with the finite text set, ordered stack, size and MapLibreTextLayoutOptions. Wrapping width is maxWidth * size logical pixels; zero means unbounded. Line height and alignment use the existing Parley options.
4. Pass the returned catalog by style-layer id to MapLibreStyle.Parse. Completed vector snapshots remain usable after disposing the engine and closing all font streams.

Preparation inherits catalog enumeration, text, snapshot-output budget and cancellation checks. Cancellation is checked between synchronous native shaping calls, not within one native call. The caller owns backend peak allocations and engine disposal even on failure.

Letter spacing is converted from em to logical pixels and applied by native Parley before line breaking; native spacing is bounded to 1024 logical pixels in magnitude. Nonzero spacing requires the additive native spacing export; old ABI2 libraries retain the zero-spacing path but must be rebuilt for nonzero spacing. Color-font paint geometry not representable by the current vector-only map catalog is rejected. Left/right map to Parley Start/End with automatic bidi direction; exact physical justification and MapLibre shaping/wrapping parity remain unverified. This does not implement glyph PBF acquisition, dynamic reflow, sprite loading, or GPU/Browser compatibility validation.

For own-font distance text, `MapLibreParleyText.PrepareDistanceAtlas` combines the same registered-font shaping with `MapLibreTextDistanceAtlas.Prepare`. Supply explicit atlas dimensions/resolution/range/field cap/generation budget and a separate outline snapshot budget. The immutable CPU result copies shaped positions and original text/advance anchors, survives engine disposal, and retains no font engine or outline snapshots. Upload its raw-linear RGBA8 pixels outside Record, adopt using the supplied manifest/known encoding after confirmed completion, then call `Bind` with a live owner's sprites to obtain a normal layer-keyed typed text catalog. Existing submission pinning and stop/drain remain mandatory. This does not equate local shaped glyph IDs with remote Unicode PBF IDs, automatically acquire fonts, upload/cache resources, or establish official complex-script/golden parity.

Signed MapLibre letter spacing is forwarded in em*preparation-size units to the
existing native tracking engine, including negative values. The backend's
absolute1024-pixel limit remains unchanged; large positive or negative products
fail rather than silently clamp. For fixed-anchor text-justify:auto styles,
prepare the concrete left/center/right layout selected by the anchor. Catalog
matching validates that choice at import.

Finite feature demand can be collected first with
`MapLibreTextDemand.Collect(MapLibreStyle.CompileTextField(fieldJson, transform),
selectedFeatures, zoomSamples)`. The shared field compiler preserves importer
tokens/case transforms. Pass `demand.Texts` to the registered-font preparation
adapter, or use `demand.PrepareCatalog` with a backend honoring the exact supplied
font/size/layout contract. Account retained demand beside outline/atlas budgets;
the planner's font/source selection is deliberately host-owned. No shaping is
performed by a MapSession Record call. A real Latin/Japanese regression verifies
finite demand→native registered shaping→engine disposal→distance generation;
this does not provide automatic font URL discovery or live catalog refresh.

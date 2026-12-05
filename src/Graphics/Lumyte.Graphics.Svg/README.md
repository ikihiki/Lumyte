# Lumyte.Graphics.Svg

Initial strict static SVG adapter using pinned usvg 0.45.1 and the existing DrawingCanvas2D path/paint commands. No raster-only fallback.

```csharp
using Lumyte.Graphics.Svg;
var svg = SvgDocument2D.Parse(svgUtf8Bytes);
canvas.Begin();
svg.Draw(canvas);
var drawing = canvas.End();
```

Supports solid and sRGB linear/radial gradient fills/strokes (including normalized dash arrays and offsets), fill rules, vector clip sibling unions (including nested group intersections), affine transforms, viewBox, basic shapes, curves, internal use and usvg-resolved CSS. The input must be uncompressed UTF-8 (maximum 4 MiB). No external resources are loaded. Unsupported normalized features throw FormatException; upstream may already discard invalid/unknown SVG features. See the [Japanese decision and complete exclusions](../../../docs/adr/graphics/GRAPHICS-0039-static-svg-usvg.md).

Native desktop source builds use the repository Fallout/RustToolchain workflow and copy the platform library and notices to output/publish. Browser and NuGet packaging are not supported. Cross deployment requires a tested target library plus its notices, LumyteBuildUsvgNative=false, and both LumyteUsvgNativeOutput (including notices) and LumyteUsvgNativePath (explicit target library) overrides. Missing libraries remain explicit .NET loader errors.


## Static SVG expansion

The first incremental extension splits dashed strokes into vector subpaths using
usvg's tiny-skia geometry before the SVG transform. It retains paint order,
stroke caps/joins and fill geometry; it does not rasterize.
Curve-length measurement is numerical, so arbitrary zoom is not a promise of
pixel equivalence with a browser. Path/output budgets still apply.

Clip contours now replay as vector clip-stack unions within each clipPath and
intersections between nested group scopes. Each sibling retains its independent
nonzero/even-odd winding predicate, including opposite winding and holes.
Transforms and caller/sibling clip isolation are preserved. The existing renderer
evaluates union coverage at the same AA samples as ordinary vector clips; no SVG
image fallback is used. Normalized groups inside clipPath, including clipped children and internal use,
are evaluated as a boolean vector-source tree: siblings union first and each
nested clip intersects only its own branch. A nested child's intersection never
incorrectly constrains its unclipped siblings. The private native
word stream adds clip/save/restore opcodes; managed and native builds must match.

Linear/radial paints preserve usvg-resolved gradient transforms, focal points,
spread modes and stop alpha. SVG's unit [0,1] spread interval is retained even
when the first/last source stops are inset. The paint engine interpolates
straight-alpha encoded sRGB, then decodes and premultiplies the
linear-light result for composition. Existing paint factories keep linear-light
interpolation by default; SVG explicitly selects sRGB. Both GPU interpreters and
the fixed-record gradient-sharing key preserve this distinction.

Explicit non-sRGB color-interpolation attributes and CSS color-interpolation
declarations are rejected because usvg's public gradient tree does not retain
them. No sampled-stop approximation is used.

Normal group opacity now composes the completed vector source once using an
isolated Layers/Opacity paint DAG, not child opacity multiplication. This retains
pure DrawingCanvas2D replay without a RenderGraph dependency or a raster fallback.
Strokes inside these groups are expanded to vector outlines after dash splitting;
paint order, transforms, gradient coordinates and child clip scopes survive.
Nested groups retain their own completed-source opacity. Destination-dependent
blend modes and explicit isolation remain unsupported, and existing paint DAG
depth/node budgets apply.

Complex clip expressions reuse the same isolated vector DAG recording as normal
opacity groups, with opaque clip geometry and source-in intersections. They
retain pure replay and obey the existing graph depth/node budgets. This is not
support for SVG mask elements; those remain rejected.

Masks, patterns, images, text and filters remain later extensions. Active content,
external-resource loading and raster-only fallback remain outside the contract.

Coincident linear endpoints use the final stop. External radial focal points are
projected to the outer circle with a one-part-per-million inward numerical inset.

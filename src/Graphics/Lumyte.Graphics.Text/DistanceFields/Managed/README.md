# Managed distance-field query workspace

These internal files adapt the MIT-licensed generation core from
[SeasonMSDF commit 710e12ec7fd8e30553118cf33ff03778ca2854c2](https://github.com/SeasonRealms/SeasonMSDF/tree/710e12ec7fd8e30553118cf33ff03778ca2854c2/core).
The copyright and full MIT permission notice are retained in
[THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md), which is distributed with the assembly.
Files were taken from the published source, not reconstructed from a binary.

The package remains responsible for geometry, edge coloring, projections, scalar types and sign correction.
The selected source is isolated in an internal namespace, preserving the existing public 2D and Text APIs.
The vendored formatting is excluded from repository style analyzers by the local `.editorconfig`.

| Local file | Upstream source |
| --- | --- |
| ShapeDistanceFinder.cs | core/ShapeDistanceFinder.cs |
| EdgeSelectors.cs | core/EdgeSelectors.cs |
| MSDFErrorCorrection.cs | core/MSDFErrorCorrection.cs |
| EquationSolver.cs | core/EquationSolver.cs |
| BitmapInterpolation.cs | core/BitmapInterpolation.cs |
| QuadraticDistance.cs | QuadraticSegment.SignedDistance in core/EdgeSegment.cs |
| MsdfGenerator.cs | MSDF/MTSDF loops in core/Msdfgen.cs |

Local changes:

- A query workspace retains contour selectors and overlap combiners for one generated image. Reset restores the original fresh-selector state, preserving traversal and numerical results.
- Contour winding is computed once after shape normalization and coloring, together with contour bounds.
- Fixed-size equation and interpolation temporaries use stack spans. Error-correction classifiers are reused for successive synchronous tests.
- Quadratic distance calculations use the same solver and arithmetic with stack storage. Other edge types use the package implementation.
- Generation checks cancellation between rows. All mutable workspaces belong to one invocation, so parallel workers do not share scratch state.

`DistanceFieldWorkspaceTests` compares the output against the unmodified SeasonMSDF package, including holes, overlaps, curves, contour reversal and parallel invocations. The Unicode range and atlas placement policy are unchanged.

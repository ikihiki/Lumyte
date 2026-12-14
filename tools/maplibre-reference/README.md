# Official expression reference corpus

cases.json is our bounded authored input corpus, not upstream fixture coverage.
generate.cjs evaluates it with the official npm package pinned to 27.1.0.
Generated JSON records package version and registry integrity and is embedded in
the CPU test assembly. Normal tests require neither Node nor network access.

Regenerate from the repository root:
    npm install --prefix /tmp/lumyte-maplibre-reference --ignore-scripts --no-audit --no-fund @maplibre/maplibre-gl-style-spec@27.1.0
    node tools/maplibre-reference/generate.cjs /tmp/lumyte-maplibre-reference/node_modules/@maplibre/maplibre-gl-style-spec

Inspect the fixture diff, then run the official Fallout Maps Session suite.
The direct evaluator does not apply property fallback; parse/runtime errors are
recorded as errors. Number formatting, property-specific defaults/type checking,
color/format/image values and comprehensive upstream fixtures remain out of scope
for this small corpus. No renderer is delegated to JavaScript.

The corpus now includes176 cases, including118 added interpolation inputs:
cubic-Bezier numeric curves and arrays, interval/end-point clamping, single-stop
constants, zero-base exponential behavior and rejected control specifications.
Cubic timing reuses Lumyte.Mathematics.CubicBezierTiming, whose bounded inverse-x
solver is more precise than the official package's unit-Bezier x-error1e-6
termination. Only those fixtures carry an explicit absolute result tolerance5e-6;
all other numeric cases retain1e-10. The test limits accepted tolerance values.
Analytical native tests separately assert exact curve results to12 decimal places.
These normalized authored examples do not establish arbitrary-magnitude error
bounds, full static expression typing or comprehensive upstream compatibility.

The corpus now totals323 authored cases after147 LAB/HCL/degenerate additions.
Color-valued official results serialize via Color.rgb as straight, bounded sRGB
plus alpha. The test compares against `SRgba<float>` with explicit per-fixture
absolute tolerance2e-5 (5e-5 for cubic timing), reflecting float storage and the
reference timing solver. These cases include neutral hues, shortest-arc hue
selection, transparent colored endpoints, gamut clipping, endpoint coercion,
single-stop unused inputs and rejected noncolor outputs. Full nested unclipped
gamut retention and CSS color parsing equivalence are not established.

The corpus now totals517 cases after194 OKLab/OKLCH additions. These reuse the
LAB/HCL control/end-point/neutral/gamut cases and add asymmetric alpha weights,
fully transparent endpoints and powerless hues. OKLab interpolates alpha-weighted
Cartesian components; OKLCH weights lightness/chroma but interpolates shortest-arc
hue separately, matching the pinned reference. Existing color tolerance limits
remain unchanged; no extra blanket precision relaxation is introduced.

The corpus now totals640 authored cases, adding123 object/typed-array/conversion
comparisons. Recursive dictionary results are compared as well as arrays. These
exposed and corrected array typeof element/length descriptions, object JSON
serialization (including supplementary Unicode), and string-to-color coercion
for to-rgba. Only to-rgba channel fixtures use5e-6 absolute tolerance for
`SRgba<float>` storage multiplied by255; no global tolerance change.
Inherited JavaScript prototype lookups (e.g. get "__proto__" on an object without
that own key) are deliberately not included as passing compatibility cases:
the native evaluator uses own ordinal JSON keys, whereas the JS evaluator can
see inherited prototype members. This remains a documented semantic divergence,
not a claim of full object compatibility. Explicit own "__proto__" keys are tested.

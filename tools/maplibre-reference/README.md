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

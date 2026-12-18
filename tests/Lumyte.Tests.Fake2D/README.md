# Fake2D test support

This non-test library provides `Lumyte.Tests.Fake2D` to Map, SVG and UI CPU tests.
Its only direct project dependency is `Lumyte.Graphics.Drawing2D`.

Call `Begin()`, pass the canvas to the subject under test, and call `End()` to
obtain the recorded drawing commands. `Describe()` produces structural contract
snapshots. Opacity/blend groups are recorded, not rasterized. No native graphics
device is created. See [the shared testing guide](../Shared/README.md) for
snapshot update rules and the separate render-graph/host test boundaries.

Fake2D自身の変更検出・clip比較のCPU検証は、`../Lumyte.Tests.Fake2D.Tests`に置きます。
SVG等の利用側は`ObservedCommands()`で命令を観測し、Drawing2D内部への直接参照を持ちません。

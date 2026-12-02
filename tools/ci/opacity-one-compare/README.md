# Unit-opacity controlled browser comparison

This exploratory comparison is not a timeout fix or a production adoption gate.
The only product change removes exact unit-opacity compiler nodes, preserving
public paint graphs, child traversal, nonunit opacity, sampling and clipping.

Both variants are fresh normal Release browser publishes from the same harness
commit. Baseline restores only DrawingProgram2D.cs from d841ca56; source hashes
prove the effective product baseline and sole candidate change. Both use
SDK10.0.403, full trimming, Optimize and SIMD. Managed AOT is not enabled.

A comparison-only external MSBuild import freshly compiles20 WGSL-only shader
assets identically on both variants. Normal sources, defines and targets remain
unchanged. No DXIL/DXC is needed; DXIL, SPIR-V and native coverage are not claimed.
Historical artifacts and cached shader binaries are not substituted.

Before rendering, all36 managed assemblies are bound to their deployed Webcil
ranges. CLI metadata differs only in validated MVID and method/static-data RVA
addresses. Signatures, attributes, resources and static data remain checked.
Only DrawingProgram2D.CompilePaint may have a different method body. Unknowns
fail qualification. Both outputs and linked inputs are sealed before measuring.

The common verifier adds only an opt-in PNG recorder, preserving every original
assertion and deadline. PNG writes follow the recorded completion time. Every
returned PNG is decoded and compared with exact RGBA equality. Different capture
counts are unqualified, never silently aligned. No tolerances are widened.

Cases run serially with fresh profiles on one runner: normal A/B, sequential
A/B/B/A, then same-content A/B. A failed normal control stops the campaign without
a performance claim. Other failures remain failures. Every attempted observation
is retained. There are no favorable retries, native profilers or policy changes.

PNG19 measurements are CPU wall latency, not GPU timestamps. Two observations per
sequential variant are exploratory, not a distribution or historical-host proof.
Green means the cases and exact pixels pass, not that the candidate is faster.
Report every observation and ordering before recommending a further comparison.

Before adoption, keep broader GPU pixel/lifetime gates and add a separate nonunit
physical256-instruction fixture without weakening existing assertions; unit-only
capacity fixtures no longer guarantee that physical boundary. Uploads contain
only reports, hashes, logs and public-demo PNGs, not product/linked assemblies or
raw shader binaries.

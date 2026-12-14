# Test lane discovery without a hand-maintained catalog

## Problem

`build/TestLanes.json` duplicates the solution project list, xUnit Execution traits, default integration projects, and legacy integration class names. `Build.SelectTestLane` rejects new projects missing from that file; `LaneInventoryDiscoverer` rejects discovered lane membership that differs from its declared `Lanes`. A correct new test can therefore fail CI solely because a separate manifest was not edited.

The current main catalog contains 61 projects, 20 legacy integration-class entries and 7 default-integration projects. These are migration inputs, not inventories to maintain in this document.

## Recommended design

Use real xUnit discovery as the only test-classification authority. Do not replace JSON with another hand-maintained YAML, XML, C# list, or project-name heuristic.

1. Enumerate host-compatible test projects from the canonical solution and evaluated `IsTestProject` metadata. New solution members participate without another registration step.
2. Classify discovered test cases from method/class `Execution` traits. No trait means Cpu; `Integration` and `Gpu` opt into external dependencies. Preserve parameterized-case, fixture and conditional compilation semantics by using the existing xUnit discoverer, not source-text scanning.
3. Annotate the legacy IntegrationClasses in their source. For default-integration projects, annotate their test classes. GPU method traits take precedence over a class Integration default. Reject unknown values and conflicting method-level declarations rather than silently executing GPU work in Cpu.
4. Discover each compiled test assembly once before execution, without running test methods or constructing fixtures. Reuse that discovery result for project lane membership and case selection; do not launch three complete discovery passes. Prototype discovery cost and dependency resolution before replacing the current runner.
5. Execute only projects with cases in the requested lane. A project with no cases in a lane is normal and is not a missing/empty TRX failure. Reject an explicitly selected project/lane with zero matching cases, and preserve errors for missing assemblies or actual discovery failures.
6. Keep SDK test execution and its existing theory/fixture semantics. Derive project-local filters and diagnostics from discovery; keep the existing full-discovery audit, but compare selected cases rather than a second hand-maintained lane list.
7. If cross-process discovery data is necessary, write a generated XML inventory under artifacts, not a source-controlled catalog. It must be regenerated for the exact binaries and must never require manual edits. SDK-required generated `.slnf` JSON and result serialization are separate from the manual classification problem.

## Migration and acceptance

- First add discovery/selection regression coverage while the old catalog remains as a temporary comparison oracle.
- Migrate legacy integration classifications to source traits and compare case IDs/lane assignment with the old behavior on Linux and Windows.
- Verify a new test project and a new GPU test need no catalog edits, mixed projects remain exclusive, conditional platform classes work, theories are counted correctly, and discovery does not create a native device.
- Verify missing binaries, malformed traits and discovery errors still fail explicitly; only an empty non-selected project lane becomes non-fatal.
- Remove TestLanes.json and its environment-variable consumer together. Update build orchestration fixtures, prebuilt-consumer paths, and documentation in the same change.
- Measure discovery and end-to-end lane overhead before rollout; do not trade a registration failure for repeated full-suite discovery.

## Status

This is a migration proposal. The main merge retains the existing TestLanes.json runner; catalog removal has not been implemented by this document.

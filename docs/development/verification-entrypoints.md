# Test and benchmark entry points

Use the Fallout `Test` and `Benchmark` targets to select work.
Selections are independent of the runner's options.

## Selection

- `--categories`: comma-separated category patterns. Alternatives are OR;
  categories and project selections are intersected.
  Test defaults to `Cpu`; `Cpu,Integration`, `Gpu`, and `*` are supported.
  Benchmark defaults to `Core` (or `--benchmark-area`); areas include Core,
  Animation, Input, Audio, Graphics, and UI.
- `--project`: a repository-relative project path, directory, basename, or glob.
- `--projects-json`: a JSON string array of additional project selections.
  These alternatives are OR, including `--project`.
- `--affected-only --base <ref> --head <ref>`: intersect with affected roots
  computed from Git and the evaluated dependency graph. No affected work is success.
  Without this flag, selected tests run even when their sources did not change.
- `--include-working-tree`: include local changes in affected selection.
  Normal Test uses the working tree when head is HEAD.
- `--no-build` / `--no-restore`: preserve the preparation constraints.
  Missing required cache entries do not silently invoke compilers.

Examples:

```sh
dotnet run --project build -c Release -- --target Test --categories Cpu,Integration
dotnet run --project build -c Release -- --target Test --project '*Signals*'
dotnet run --project build -c Release -- --target Test \
  --projects-json '["tests/Core/Lumyte.Memory.Tests","*Signals*"]' --categories Cpu
dotnet run --project build -c Release -- --target Test --categories '*' \
  --affected-only --base origin/main --head HEAD
```

TestCpu, TestIntegration, and TestGpu remain category aliases for the same
execution path. Saved-plan phase targets retain their explicit plan contract.
Native Rust tests, sample validation, AOT sample execution, and browser contracts
are separate non-xUnit validation operations, not additional managed-test selectors.

## xUnit and VSTest options

The repository currently runs xUnit through `dotnet test` and its VSTest adapter.
Pass a literal JSON argument array using `--test-arguments-json`.
Use the adapter's runsettings after `--`; this is not an xUnit console-runner CLI.

```sh
dotnet run --project build -c Release -- --target Test --categories Cpu \
  --project '*Memory.Tests' \
  --test-arguments-json '["--filter","FullyQualifiedName~Allocation","--","xUnit.MaxParallelThreads=2"]'
```

Spaces and shell metacharacters remain inside their argument; no shell splitting
or interpolation is performed. Build/restore, project, framework, runtime and
MSBuild-property overrides belong to build selection, not runner arguments.
Unsupported runner options fail normally. Test failures are never cache hits.
Existing `--test-concurrency` and `--test-diagnostics` remain available.
Category-owned support projects and runtime deployment assets are preserved.

## BenchmarkDotNet options

Use `--benchmark-mode screen|compare|diagnose` for measurements and
`--benchmark-list` for the compiled catalog.
Use `--benchmark-category` for BenchmarkDotNet case categories, distinct from
the Core/Graphics/etc. project execution areas.

```sh
dotnet run --project build -c Release -- --target Benchmark --categories Core,Animation \
  --projects-json '["Lumyte.Signals.Benchmark","Lumyte.Animation.Benchmark"]' --benchmark-list
dotnet run --project build -c Release -- --target Benchmark --categories Core \
  --project Lumyte.Signals.Benchmark --benchmark-mode screen --benchmark-filter '*Signal*' \
  --benchmark-arguments-json '["--exporters","json"]'
dotnet run --project build -c Release -- --target Benchmark --categories Core \
  --project Lumyte.Signals.Benchmark --benchmark-arguments-json '["--help"]'
dotnet run --project build -c Release -- --target Benchmark --categories Core \
  --affected-only --base origin/main --head HEAD --benchmark-list
```

The runner receives additional arguments unchanged. Do not duplicate a filter
already supplied through `--benchmark-filter`; use that option instead.
Unknown options remain runner errors. Help/list-only runner invocations are
recorded as informational, not successful timing measurements.
Existing Release-only, frozen-input, mode, integrated-hardware opt-in and
bounded execution policies remain in force. Custom non-BenchmarkDotNet graphics
diagnostic executables are not implicitly treated as BenchmarkDotNet projects.

BenchmarkSignals is a project-selection alias for Benchmark, not an extra test or
sample-validation pipeline. Use the same explicit mode or informational options.

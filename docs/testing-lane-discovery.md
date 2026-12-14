# Test project discovery

The build no longer uses a source-controlled test catalog. Register a test project
in the canonical solution as usual; no JSON entry or declared lane inventory is
needed.

## Project names

Discovery selects solution members with an explicit `IsTestProject=true`:

- `*.Tests`: CPU by default.
- `*.IntegrationTests` or `*.Integration.Tests`: Integration by default.
- `*.GpuTests` or `*.Gpu.Tests`: GPU by default.

Executable smoke programs without IsTestProject are not test assemblies even if
their names end in IntegrationTests. Fake tools and benchmark executables are not
selected. Existing host compatibility rules exclude Windows-only projects on Linux.

Mixed projects may retain method/class `Trait("Execution", "Integration")` and
`Trait("Execution", "Gpu")`. GPU traits are excluded from Integration, and both
are excluded from CPU. Legacy native defaults and class exceptions now live next
to those tests as Integration traits, not in a second project/class registry.

The selected projects are written to generated XML .slnx/.targets files under
artifacts/test-lanes. The SDK owns ordinary discovery and execution. Empty
nonmatching project lanes are normal: there is no catalog-drift or mandatory
nonempty-inventory check. Missing assemblies, SDK errors and test failures still
fail the target.

## Entry points

Use TestCpu, TestIntegration, or TestGpu. Test defaults to TestCpu and never opts
into GPU or broad process integration merely because a new project was added.
TestGpuValidation additionally captures the pipeline-validation executable.

A new independent integration/GPU project can use the corresponding name instead
of annotating every case. GPU methods embedded in a mixed project must still be
marked Gpu; naming does not inspect method bodies or create devices during discovery.

To choose an existing project without another custom selector:

```sh
dotnet run --project build -c Release -- --target TestCpu --project tests/Core/Lumyte.Memory.Tests
dotnet run --project build -c Release -- --target TestIntegration --no-build --no-restore --host-only
```

Do not reintroduce a per-project JSON/YAML/C# list or a parallel source-scanning
test runner. Build definitions are thin Fallout targets; their wiring is exercised
by the actual CI jobs, not by a second fake-process execution framework.

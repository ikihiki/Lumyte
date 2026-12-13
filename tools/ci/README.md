# CI artifact transport

## CPU common-runtime-folder pilot

The CPU job downloads `prebuilt-cpu-linux-x64`, containing one common runtime
folder (`artifacts/ci/cpu/bin`) plus the existing DXC runtime sidecars. It does
**not** download each project's bin/obj tree or the NuGet package cache.

The authoritative CPU project selection remains `build/TestLanes.json` and the
canonical solution. Export its existing aggregate without compilation:

```sh
dotnet run --project build -c Release --no-build --no-restore -- \
  --target Compile --build-lane cpu --host-only --no-build --no-restore
dotnet restore tools/ci/CpuRuntime/CpuRuntime.csproj -p:Configuration=Release
dotnet build tools/ci/CpuRuntime/CpuRuntime.csproj -c Release --no-restore -p:BuildProjectReferences=false
python3 tools/ci/prebuilt.py create "$RUNNER_TEMP/prebuilt/cpu-linux-x64.tar.gz" \
  --kind cpu --project-filter artifacts/ci/cpu.slnf \
  --resolved-runtime artifacts/ci/cpu-resolved/bin --rid linux-x64 \
  --configuration Release --sdk 10.0.403 \
  --nuget-root "$GITHUB_WORKSPACE/artifacts/dev-env/nuget-packages"
```

The generated aggregate project references the selected tests and runner, using
standard NuGet/MSBuild dependency resolution to select one common library graph.
Only this helper is compiled; project references use `NoBuild=true`,
`BuildProjectReferences=false` and the existing consumer compilation guard.
The output path is local to the helper project, never a global `-o` override of
its references. The helper lives outside the build runner's source/guard directory; the original
runner and product guards remain unchanged.

The exporter starts with this SDK-resolved output folder. Original test assemblies
must match the selected projects byte-for-byte. SDK-selected library DLLs and their
symbols/docs are authoritative; project-local runtime manifests and extra test
data are then copied once. Conflicting test data still fails the producer.
Without an SDK-resolved folder, conflicting DLLs also fail instead of being chosen
by enumeration order. Project-specific DLL, deps.json
and runtimeconfig.json files remain separate. The current repository layout is
`bin/<configuration>/net10.0`; missing selected runtime files fail closed rather
than silently omitting a project. A clean staging folder is required.

There is no custom archive deduplication format, content store, or hardlink
reconstruction. The existing verified tar/gzip transport is unchanged. CPU
artifacts have their own identity kind and reject unexpected payload folders,
project intermediates and package-cache entries.

The consumer runs the transferred build runner directly. With
`--cpu-test-directory artifacts/ci/cpu/bin`, it runs VSTest once per selected
assembly, applying that project's original CPU filter. Cross-project execution
remains sequential and xUnit's bounded method concurrency is preserved. Original
unfiltered discovery inventories and fresh, nonempty per-project TRX reports
are still required. The copied BuildFixture runner path is adjusted to the
shared runner rather than transferring a second runtime tree.

Other lanes still use the full native artifact. They need MSBuildWorkspace,
packaging or other build metadata; this pilot does not change their execution.
The shared native producer still compiles the solution once; the CPU staging
step compiles only the empty aggregate helper and copies already-built test files.
CI enables the prebuilt-consumer guards during that helper build to reject any
canonical product recompilation.

### Validation and measurement

```sh
python3 -m unittest discover -s tools/ci -p 'test_*.py' -v
bash tools/ci/smoke-prebuilt.sh cpu
```

The SDK smoke removes producer bin/obj and NuGet state, extracts only the CPU
runtime folder, executes the actual xUnit adapter with VSTest, and verifies the
consumer restore/compilation guard. This does not replace the full CPU lane in
Actions.

Each create logs file count, uncompressed bytes and archive bytes after verifying
the archive. Compare native and CPU values from the same producer job, including
extra CPU staging/sealing/upload costs. Compare download and verify/extract
step durations with the previous full-native CPU consumer. The per-assembly
VSTest startup overhead must also be included when comparing total CPU duration.
Do not infer a critical-path improvement from smaller artifacts alone.

## Additional managed shared runtimes

Linux x64 GPU and managed Integration now use independent SDK aggregates under
`tools/ci/GpuRuntime` and `tools/ci/IntegrationRuntime`. Selection, import, staging,
artifact kind and output paths use the matching lane instead of `cpu`. Each
payload contains one common runtime folder and DXC sidecars, never bin/obj trees
or a NuGet cache. DLL conflicts use SDK dependency resolution; conflicting data
still fails closed. `--test-runtime-directory` preserves project-local filters,
fresh discovery inventories and TRX checks; GPU retains blame and serial mode.
The GPU aggregate also includes the pipeline-validation executable, run directly.

Managed Integration is a separate required job. Distribution, process/browser
bridge, diagnostic and windowing checks remain in the original Integration job
with the full artifact; they have not been removed or falsely declared runtime-only.
ARM64/Windows Integration, Quality, Browser and AOT transport are unchanged in
this stage. Do not infer a total-CI speedup: the extra aggregate/upload jobs and
remaining auxiliary consumers must be included in measurements.

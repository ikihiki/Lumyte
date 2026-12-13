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
python3 tools/ci/prebuilt.py create "$RUNNER_TEMP/prebuilt/cpu-linux-x64.tar.gz" \
  --kind cpu --project-filter artifacts/ci/cpu.slnf --rid linux-x64 \
  --configuration Release --sdk 10.0.403 \
  --nuget-root "$GITHUB_WORKSPACE/artifacts/dev-env/nuget-packages"
```

The exporter merges the selected test runtime folders and the existing build
runner runtime into that single folder. Identical relative paths with identical
contents are copied once. A conflicting DLL or other runtime file fails the
producer instead of silently choosing a version. Project-specific DLL, deps.json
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
step copies already-built files and does not compile them again.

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

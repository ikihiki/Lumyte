# Published test categories

## Projects and discovery

`tests/Categories/TestCpu.proj`, `TestIntegration.proj`, and `TestGpu.proj` are MSBuild traversal projects. Their shared targets collect conventional `*.Tests.csproj` / `*.GpuTests.csproj` names by glob, constrained to the producer's canonical solution and host platform. There is no hand-maintained test JSON catalog. Executable smoke projects are not test assemblies.

Generic mixed assemblies retain Execution traits. Dedicated `*.Integration.Tests` and `*.Gpu.Tests` projects can use their name as the default category. CPU excludes these dedicated external categories. Per-assembly output directories prevent dependency/content filename collisions.

## Publish

```sh
dotnet publish tests/Categories/TestCpu.proj -c Release
dotnet publish tests/Categories/TestIntegration.proj -c Release
dotnet publish tests/Categories/TestGpu.proj -c Release
```

After a matching producer build, append `--no-build --no-restore`. Outputs are under `artifacts/test-publish/{Cpu,Integration,Gpu}`. A local subset can override `-p:TestProjectPattern="/absolute/path/to/Example.Tests.csproj"`; this is not another registered list.

Each publication contains test DLLs, dependencies, adapters, runtime configuration, test data, a generated `projects.txt`, and `_runner/Test<Category>.proj` plus its shared MSBuild targets. `projects.txt` is generated from the glob on every publication and never edited manually. GPU's normal full publication also includes the native Documentation Runner used by pipeline validation.

Use a fresh dedicated publication directory for independent builds/RIDs. Do not merge publications from different producers or configurations. CI transports each category in a separate same-run, RID-specific `.tar.gz` artifact, preserving executable permissions.

## Execute on another machine

Copy or extract the entire category directory, then run its included project:

```sh
dotnet msbuild /path/to/Cpu/_runner/TestCpu.proj -target:Test
dotnet msbuild /path/to/Integration/_runner/TestIntegration.proj -target:Test
dotnet msbuild /path/to/Gpu/_runner/TestGpu.proj -target:Test
```

The Test target reads only the generated publication inventory and executes published assemblies with `dotnet vstest`. It never restores projects, compiles product code, reads producer `bin/obj`, or loads the Fallout runner. The checkout is not needed for managed test execution. The execution machine still needs a compatible .NET SDK/runtime and the category's external capabilities/tools, such as OpenAL, Slang/DXC, X11, or a configured GPU/software driver.

Optional execution properties:

- `TestResultsRoot`: directory for TRX/results (default: `results` inside the publication).
- `TestProjectName`: one published project name.
- `TestFilter`: explicit VSTest case predicate for a focused diagnostic run.
- `TestConcurrency`: bounded CPU method concurrency.

Source-checking assertions were removed, not redirected back to a checkout. Fixed expected-value JSON and fonts are published test data. Tests may construct their own temporary inputs, but do not inspect implementation source files from the repository. Engine-free WebView helper binaries are published beside the owning tests.

## CI boundary

Native producers publish category artifacts after their one host build. CPU and GPU test jobs consume only category publications. Integration test assemblies also run from category publications; existing workspace artifacts remain available to separate package/sample/diagnostic distribution checks and quality jobs. Browser/AOT publication jobs retain their separate existing artifacts.

CI setup, artifact transport and environment provisioning remain workflow responsibilities. The managed Test target is not an installer or a source-checking build validator. Actual Windows/GPU/full-category runs must be validated on their corresponding CI environments; a relocated CPU subset is only a portability smoke test.

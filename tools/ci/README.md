# CI artifact transport

## Standard commands only

Required CI (`composition.yml`) and the CPU-image comparison workflow no longer
invoke the custom Python artifact collector/verifier. Dependencies and shared
managed runtime outputs are resolved by the .NET SDK:

```sh
dotnet restore tools/ci/CpuRuntime/CpuRuntime.csproj -p:Configuration=Release
dotnet publish tools/ci/CpuRuntime/CpuRuntime.csproj -c Release --no-restore -p:BuildProjectReferences=false -o artifacts/ci/cpu/bin
```

The existing classified selection exports ProjectReference and Content metadata
for the SDK. The same commands apply to GpuRuntime. Standard publish gathers
reference content, resolves common DLL versions, and rejects conflicting publish
paths with NETSDK1152; no custom copy/deduplication program is used. Independent
test/runner deps.json and runtimeconfig.json files are declared publish content.
Native source-build/validation hooks run before Build, not during reference-content
queries. Consumer compilation/restore guards are unchanged.

Each archive and extraction is one shell line, for example:

```sh
mkdir -p artifacts/ci-transfer && tar -czf artifacts/ci-transfer/cpu-linux-x64.tar.gz artifacts/ci/cpu/bin artifacts/dev-env/dxc
tar -xzf artifacts/ci-download/cpu-linux-x64.tar.gz
```

GitHub's standard upload-artifact/download-artifact actions transfer each archive
within the same workflow run. Tar preserves executable modes and symlinks on all
runners; Windows archive steps use Git Bash. There is no additional custom
manifest, hashing, dependency collector or archive verification in this path.

CPU and GPU transfer one common runtime folder plus DXC. GPU preserves cold-cache
coverage, per-project filters, blame, serial execution and pipeline validation.
Integration remains on its original bin/obj layout because prebuilt-package and
WebView helper contracts consume original product/sample outputs. Those tests
have not been disabled or dropped. Native/Browser/AOT/Quality consumers likewise
use a one-line standard tar archive of their existing build/runtime folders and
NuGet cache; this change does not claim that their payload is minimal or that
all lanes have a shared runtime yet.

The legacy `prebuilt.py` module remains for dependency-image cache tooling and its
compatibility smoke tests, not for transferring required CI job artifacts. GPU
runtime provisioning and dependency-image helpers are separate from transport.

## Verification

Run the Build CI-interface tests and parse both workflows. Check that no workflow
calls `tools/ci/prebuilt.py`, and each archive/extract step has a one-line run.
Validate real CPU/GPU jobs after publishing; a reduced payload alone does not
prove a shorter critical path. Include producer publish/upload, consumer
download/extraction and all test execution when comparing timings.

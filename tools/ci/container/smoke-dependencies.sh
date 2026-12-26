#!/usr/bin/env bash
# Same-run artifacts use preinstalled NuGet files, with no network available.
set -euo pipefail
image="${1:?Usage: smoke-dependencies.sh IMAGE NEW_OUTPUT_DIRECTORY}"
out="${2:?Supply a new evidence directory}"
repo="$(git rev-parse --show-toplevel)"
mkdir "$out"
out="$(cd "$out" && pwd)"
git archive HEAD | tar -xf - -C "$out"
# Exercise the current transport even before these edits are committed.
cp "$repo/tools/ci/prebuilt.py" "$out/tools/ci/prebuilt.py"
docker run --rm --network none -v "$out:/workspace" -w /workspace "$image" bash -euc '
    # This generated bind-mount belongs to the host runner, not container root.
    # Trust only this owned disposable snapshot, never a wildcard.
    git config --global --add safe.directory /workspace
    git init -q
    git add .
    git -c user.name=Smoke -c user.email=smoke@invalid commit -qm fixture
    mkdir -p /opt/lumyte/empty-feed artifacts/nuget
    export RestoreSources=/opt/lumyte/empty-feed NuGetAudit=false
    export GITHUB_RUN_ID=dependency-image-smoke GITHUB_RUN_ATTEMPT=1
    source tools/setup/environment.sh
    /opt/lumyte/dev-env/mise-bin/mise trust /workspace/mise.toml
    source tools/setup/activate.sh
    dotnet run --project build -c Release -p:UseSharedCompilation=false -- --target ExportTestCache --test-cache-categories Cpu --project tests/Core/Lumyte.Memory.Tests/Lumyte.Memory.Tests.csproj --host-only
    case "$(uname -m)" in aarch64) rid=linux-arm64 ;; x86_64) rid=linux-x64 ;; *) exit 2 ;; esac
    python3 tools/ci/prebuilt.py create /workspace/dependency-delta.tar.gz --rid "$rid" --configuration Release --sdk "$(dotnet --version)" --nuget-root "$NUGET_PACKAGES" --nuget-base-manifest /opt/lumyte/nuget-base.json
    python3 - <<"PY"
import json, tarfile
with tarfile.open("dependency-delta.tar.gz") as tf:
    manifest=json.load(tf.extractfile("manifest.json"))
    assert manifest["external"], "no baseline packages reused"
    assert not any(n.startswith("nuget/") for n in tf.getnames()), "baseline unexpectedly retransmitted"
    print("Verified baseline NuGet files reused:", len(manifest["external"]))
PY
    find src tests build -type d \( -name bin -o -name obj \) -prune -exec rm -rf {} +
    python3 tools/ci/prebuilt.py extract /workspace/dependency-delta.tar.gz --rid "$rid" --configuration Release --sdk "$(dotnet --version)" --nuget-root "$NUGET_PACKAGES"
    rm -rf artifacts/build/variants artifacts/test-publish
    export LUMYTE_PREBUILT_CONSUMER=1
    dotnet artifacts/test-cache/client/_build.dll --target RestoreTestCache --test-cache-bundle artifacts/test-cache --expected-cache-category Cpu --expected-cache-commit "$(git rev-parse HEAD)" --repository-root /workspace --no-build --no-restore
    dotnet msbuild artifacts/test-publish/Cpu/_runner/TestCpu.proj -target:Test -p:Configuration=Release -p:TestResultsRoot=artifacts/test-results/Cpu
    for manifest in native/*/Cargo.toml; do
        cargo +1.99.1 fetch --offline --locked --manifest-path "$manifest"
    done
'
printf 'PASS offline NuGet/Cargo cache + delta transport; evidence: %s\n' "$out"

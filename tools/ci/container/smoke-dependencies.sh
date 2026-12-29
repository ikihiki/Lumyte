#!/usr/bin/env bash
# Explicit cache smoke: tools-only image, cold producer, then offline project consumer.
set -euo pipefail
image="${1:?Usage: smoke-dependencies.sh IMAGE NEW_OUTPUT_DIRECTORY}"
out="${2:?Supply a new evidence directory}"
mkdir "$out"
out="$(cd "$out" && pwd)"
git archive HEAD | tar -xf - -C "$out"
docker run --rm -v "$out:/workspace" -w /workspace "$image" bash -euc '
    git config --global --add safe.directory /workspace
    git init -q
    git add .
    git -c user.name=Smoke -c user.email=smoke@invalid commit -qm fixture
    mkdir -p artifacts/nuget
    export NuGetAudit=false
    source tools/setup/environment.sh
    /opt/lumyte/dev-env/mise-bin/mise trust /workspace/mise.toml
    source tools/setup/activate.sh
    export NUGET_PACKAGES=/workspace/artifacts/dev-env/nuget-packages
    dotnet run --project build -c Release -p:UseSharedCompilation=false -- --target ExportBuildCache --project tests/Core/Lumyte.Memory.Tests/Lumyte.Memory.Tests.csproj --host-only
    find src tests build -type d \( -name bin -o -name obj \) -prune -exec rm -rf {} +
    rm -rf artifacts/build/variants artifacts/build/cache
'
docker run --rm --network none -v "$out:/workspace" -w /workspace "$image" bash -euc '
    git config --global --add safe.directory /workspace
    source tools/setup/environment.sh
    /opt/lumyte/dev-env/mise-bin/mise trust /workspace/mise.toml
    source tools/setup/activate.sh
    export NUGET_PACKAGES=/workspace/artifacts/dev-env/nuget-packages
    export LUMYTE_PREBUILT_CONSUMER=1 NuGetAudit=false RestoreSources=/workspace/artifacts/nuget
    dotnet artifacts/build-transfer/metadata/client/_build.dll --target RestoreBuildCache --build-cache-bundle artifacts/build-transfer --project tests/Core/Lumyte.Memory.Tests/Lumyte.Memory.Tests.csproj --host-only --repository-root /workspace --no-build
    dotnet test tests/Core/Lumyte.Memory.Tests/Lumyte.Memory.Tests.csproj -c Release --no-build --no-restore
'
printf 'PASS tools-only image and ordinary build-entry restore; evidence: %s\n' "$out"

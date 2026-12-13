#!/usr/bin/env bash
# Real SDK smoke: owned workspace + owned NuGet root, no retained bin/obj/cache.
set -euo pipefail
repo=$(git rev-parse --show-toplevel)
product=${1:-fixture}
# Optional real relocation: copy a complete SDK, then remove its producer path
# by moving this owned copy before extraction/test. Never alter the source SDK.
source_sdk=${LUMYTE_SMOKE_SDK_ROOT:-}
root=$(mktemp -d "$HOME/.cache/lumyte-prebuilt-smoke-XXXXXX")
export GITHUB_RUN_ID=local-smoke GITHUB_RUN_ATTEMPT=1
export MSBUILDDISABLENODEREUSE=1
if [[ -n "$source_sdk" ]]; then
    mkdir -p "$root/sdk-producer"
    cp -a --reflink=auto "$source_sdk/." "$root/sdk-producer/"
    export DOTNET_ROOT="$root/sdk-producer"
    export PATH="$DOTNET_ROOT:$PATH"
fi
export NUGET_PACKAGES="$root/artifacts/dev-env/nuget-packages"
if [[ "$product" == product ]]; then
    git -C "$repo" archive HEAD | tar -x -C "$root"
    cp "$repo/Directory.Build.props" "$root/Directory.Build.props"
    cp "$repo/NuGet.config" "$root/NuGet.config"
    project=tests/Core/Lumyte.Memory.Tests
else
    project=tests/Smoke
mkdir -p "$root/src" "$root/tests/Smoke" "$root/artifacts/nuget"
cp "$repo/global.json" "$root/global.json"
cp "$repo/Directory.Build.props" "$root/Directory.Build.props"
cp "$repo/stylecop.json" "$root/stylecop.json"
cat > "$root/tests/Smoke/Smoke.csproj" <<'PROJECT'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><IsTestProject>true</IsTestProject><ImplicitUsings>enable</ImplicitUsings></PropertyGroup>
  <ItemGroup><PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.14.1" /><PackageReference Include="xunit" Version="2.9.3" /><PackageReference Include="xunit.runner.visualstudio" Version="3.1.1" /></ItemGroup>
</Project>
PROJECT
cat > "$root/tests/Smoke/Smoke.cs" <<'SOURCE'
using Xunit;
public sealed class Smoke { [Fact] public void ActualAdapterDiscovery() => Assert.Equal(42, 6 * 7); }
SOURCE
fi
mkdir -p "$root/artifacts/nuget"
kind_args=()
filter_args=()
if [[ "$product" == cpu ]]; then
    printf '%s\n' '<Solution><Project Path="tests/Smoke/Smoke.csproj" /></Solution>' > "$root/Lumyte.slnx"
    printf '%s\n' '{"solution":{"path":"Lumyte.slnx","projects":["tests/Smoke/Smoke.csproj"]}}' > "$root/cpu.slnf"
    kind_args=(--kind cpu)
    filter_args=(--project-filter "$root/cpu.slnf")
fi
cd "$root"
git init -q
# SDK installations are tools, never source-identity inputs.
git add -- . ':!sdk-producer'
git -c user.name=Smoke -c user.email=smoke@invalid commit -qm fixture
dotnet build "$project" -c Release -p:UseSharedCompilation=false -p:GenerateDocumentationFile=false -p:EnforceCodeStyleInBuild=false -p:TreatWarningsAsErrors=false -p:RunAnalyzers=false
sdk=$(dotnet --version)
python3 "$repo/tools/ci/prebuilt.py" create "$root/prebuilt.tar.gz" "${kind_args[@]}" "${filter_args[@]}" --rid linux-x64 --configuration Release --sdk "$sdk"
# Remove only this harness's producer outputs and private package cache.
find "$root/src" "$root/tests" -type d \( -name bin -o -name obj \) -prune -exec rm -rf {} +
rm -rf "$NUGET_PACKAGES"
if [[ -n "$source_sdk" ]]; then
    mv "$root/sdk-producer" "$root/sdk-consumer"
    export DOTNET_ROOT="$root/sdk-consumer"
    export PATH="$DOTNET_ROOT:$PATH"
    test ! -e "$root/sdk-producer"
    test "$(dotnet --version)" = "$sdk"
fi
# Simulate rerun-failed-jobs: producer attempt 1, consumer attempt 2.
export GITHUB_RUN_ATTEMPT=2
python3 "$repo/tools/ci/prebuilt.py" extract "$root/prebuilt.tar.gz" "${kind_args[@]}" --rid linux-x64 --configuration Release --sdk "$sdk"
export LUMYTE_PREBUILT_CONSUMER=1
if [[ "$product" == cpu ]]; then
    dotnet vstest "$root/artifacts/ci/cpu/bin/Smoke.dll" --logger:'trx;LogFileName=smoke.trx' --ResultsDirectory:"$root/results"
else
    dotnet test "$project" -c Release --no-build --no-restore --logger 'trx;LogFileName=smoke.trx' --results-directory "$root/results"
fi
build_args=(-c Release --no-restore)
# Runtime-only CPU artifacts intentionally have no project.assets.json. Exercise
# the restore guard instead of failing earlier on that absent metadata.
if [[ "$product" == cpu ]]; then build_args=(-c Release); fi
if dotnet build "$project" "${build_args[@]}" > "$root/forbidden-build.log" 2>&1; then
    echo 'ERROR: product CoreCompile was not blocked' >&2
    exit 1
fi
grep -q 'Prebuilt consumer attempted' "$root/forbidden-build.log"
echo "PASS fresh producer -> empty bin/obj/NuGet -> verified consumer; evidence: $root"

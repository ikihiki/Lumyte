#!/usr/bin/env bash
# Export exact origin/main; overlay only the new dependency-prefetch helpers.
set -euo pipefail
repo="$(git rev-parse --show-toplevel)"
main="$(git rev-parse origin/main^{commit})"
profile="${2:-native}"
case "$profile" in native|gpu|browser|native-arm64) ;; *) echo 'Profile must be native, gpu, or browser.' >&2; exit 2 ;; esac
image="${1:-lumyte-ci-dependencies:${profile}-${main:0:12}}"
sdk="$(git show "$main:global.json" | python3 -c 'import json,sys; print(json.load(sys.stdin)["sdk"]["version"])')"
base="${LUMYTE_CI_BASE_IMAGE:-mcr.microsoft.com/dotnet/sdk:${sdk}-noble}"
context="$(mktemp -d "${TMPDIR:-/tmp}/lumyte-dependencies-context-XXXXXX")"
trap 'rm -rf -- "$context"' EXIT
git archive "$main" | tar -xf - -C "$context"
# These additions are not on main until this PR lands. Preserve main product files.
for file in tools/setup/ci-apt.sh tools/setup/setup-os.sh tools/setup/install-ci-runtime.sh build/Build.Prefetch.cs build/Build.Tools.cs tools/ci/prebuilt.py \
    tools/ci/container/nuget-base.py tools/ci/container/prefetch-nuget.py tools/ci/container/Dependencies.Dockerfile \
    tools/ci/container/install-browser.sh tools/ci/container/chrome.json \
    tools/ci/container/cargo-prebuilt.py tools/ci/container/precompile-cargo.py \
    tools/ci/container/prepare-precompiled.sh tools/ci/container/image-policy.json; do
    mkdir -p "$context/$(dirname "$file")"
    cp "$repo/$file" "$context/$file"
done
# Keep main's project graph coherent during the CPM migration. The isolated
# inventory restore uses the current central contract, without overlaying main's
# product projects or their version declarations.
cp "$repo/Directory.Packages.props" "$context/tools/ci/container/central-packages.props"
python3 - "$context" "$main" <<'PYPROVENANCE'
import hashlib,json,sys
from pathlib import Path
root=Path(sys.argv[1])
files=['tools/setup/ci-apt.sh','tools/setup/setup-os.sh','tools/setup/install-ci-runtime.sh','build/Build.Prefetch.cs','build/Build.Tools.cs','tools/ci/prebuilt.py',
       'tools/ci/container/nuget-base.py','tools/ci/container/prefetch-nuget.py','tools/ci/container/Dependencies.Dockerfile',
       'tools/ci/container/install-browser.sh','tools/ci/container/chrome.json',
       'tools/ci/container/cargo-prebuilt.py','tools/ci/container/precompile-cargo.py',
       'tools/ci/container/prepare-precompiled.sh','tools/ci/container/image-policy.json',
       'tools/ci/container/central-packages.props']
(root/'tools/ci/container/prefetch-inputs.json').write_text(json.dumps({
    'main_commit':sys.argv[2], 'helper_sha256':{name:hashlib.sha256((root/name).read_bytes()).hexdigest() for name in files}},indent=2)+'\n')
PYPROVENANCE
# Resolve the mutable SDK tag once; all build stages use the same digest.
docker pull "$base"
base="$(docker image inspect "$base" --format '{{index .RepoDigests 0}}')"
key="$(python3 "$repo/tools/ci/container/image-map.py" key --profile "$profile")"
target="$profile"
if [[ "$profile" == native-arm64 ]]; then
    [[ "$(uname -m)" == aarch64 ]] || { echo "ARM64 images require a native ARM64 builder." >&2; exit 2; }
    target=gpu
fi
docker build --target "$target" --label "dev.lumyte.dependency-key=$key" --build-arg "BASE_IMAGE=$base" --build-arg "MAIN_COMMIT=$main" \
    -f "$context/tools/ci/container/Dependencies.Dockerfile" -t "$image" "$context"
printf 'Dependency image: %s\nMain commit: %s\n' "$image" "$main"

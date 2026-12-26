#!/usr/bin/env bash
# Build an exact source snapshot. PR images are validation-only; publication remains main-only.
set -euo pipefail
repo="$(git rev-parse --show-toplevel)"
main="$(git rev-parse origin/main^{commit})"
source_ref="${LUMYTE_CI_SOURCE_REF:-${GITHUB_SHA:-origin/main}}"
source_commit="$(git rev-parse "$source_ref^{commit}")"
profile="${2:-native}"
case "$profile" in native|gpu|browser|native-arm64) ;; *) echo 'Profile must be native, gpu, or browser.' >&2; exit 2 ;; esac
image="${1:-lumyte-ci-dependencies:${profile}-${source_commit:0:12}}"
sdk="$(git show "$source_commit:global.json" | python3 -c 'import json,sys; print(json.load(sys.stdin)["sdk"]["version"])')"
base="${LUMYTE_CI_BASE_IMAGE:-mcr.microsoft.com/dotnet/sdk:${sdk}-noble}"
context="$(mktemp -d "${TMPDIR:-/tmp}/lumyte-dependencies-context-XXXXXX")"
trap 'rm -rf -- "$context"' EXIT
git archive "$source_commit" | tar -xf - -C "$context"
# Resolve the mutable SDK tag once; all build stages use the same digest.
docker pull "$base"
base="$(docker image inspect "$base" --format '{{index .RepoDigests 0}}')"
key="$(python3 "$repo/tools/ci/container/image-map.py" key --profile "$profile")"
target="$profile"
if [[ "$profile" == native-arm64 ]]; then
    [[ "$(uname -m)" == aarch64 ]] || { echo "ARM64 images require a native ARM64 builder." >&2; exit 2; }
    target=gpu
fi
docker build --target "$target" --label "dev.lumyte.dependency-key=$key" --build-arg "BASE_IMAGE=$base" --build-arg "ENV_PROFILE=$([[ "$profile" == browser ]] && echo browser || echo native)" \
    -f "$context/tools/ci/container/Dependencies.Dockerfile" -t "$image" "$context"
printf 'Dependency image: %s\nMain commit: %s\n' "$image" "$main"

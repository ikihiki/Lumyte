#!/usr/bin/env bash
# Keep producer paths identical; a job-level container rewrites GITHUB_WORKSPACE.
set -euo pipefail
: "${LUMYTE_CI_IMAGE:?Supply the published image by digest}"
: "${GITHUB_WORKSPACE:?Run from a GitHub Actions workspace}"
: "${RUNNER_TEMP:?Run from a GitHub Actions runner}"
[[ "$LUMYTE_CI_IMAGE" =~ @sha256:[a-f0-9]{64}$ ]] || { echo 'An immutable image digest is required.' >&2; exit 2; }
[[ $# -gt 0 ]] || { echo 'Supply an explicit command.' >&2; exit 2; }
[[ "$GITHUB_WORKSPACE" == /* && "$RUNNER_TEMP" == /* ]] || exit 2
# Pass only build context, never repository/package credentials to test code.
args=(--rm --init --shm-size=1g -v "$GITHUB_WORKSPACE:$GITHUB_WORKSPACE"
      -v "$RUNNER_TEMP:$RUNNER_TEMP" -w "$GITHUB_WORKSPACE")
for name in GITHUB_WORKSPACE RUNNER_TEMP GITHUB_RUN_ID GITHUB_RUN_ATTEMPT \
    GITHUB_ACTIONS RUNNER_ENVIRONMENT RUNNER_OS RUNNER_ARCH CI \
    LUMYTE_PREBUILT_CONSUMER LUMYTE_PREBUILT_ROOT \
    LumyteBuildParleyNative LumyteBuildWgpuNative LumyteBuildUsvgNative; do
    if [[ -v "$name" ]]; then args+=(-e "$name"); fi
done
docker run "${args[@]}" "$LUMYTE_CI_IMAGE" bash -euc '
    source tools/setup/environment.sh
    /opt/lumyte/dev-env/mise-bin/mise trust "$GITHUB_WORKSPACE/mise.toml"
    source tools/setup/activate.sh
    # Prebuilt assets retain the producer package root; do not silently relocate it.
    export NUGET_PACKAGES="$GITHUB_WORKSPACE/artifacts/dev-env/nuget-packages"
    git config --global --add safe.directory "$GITHUB_WORKSPACE"
    exec "$@"
' lumyte-cpu "$@"

#!/usr/bin/env bash
# Keep producer paths identical for image-backed build and test commands.
set -euo pipefail
mode="${1:?Supply build or test mode}"
shift
case "$mode" in build|test) ;; *) echo 'Mode must be build or test.' >&2; exit 2 ;; esac
if [[ "${LUMYTE_CI_USE_HOST_SETUP:-false}" == true ]]; then
    [[ $# -gt 0 ]] || exit 2
    source tools/setup/activate.sh
    exec "$@"
fi
: "${LUMYTE_CI_IMAGE:?Supply the published image by digest}"
: "${GITHUB_WORKSPACE:?Run from a GitHub Actions workspace}"
: "${RUNNER_TEMP:?Run from a GitHub Actions runner}"
[[ "$LUMYTE_CI_IMAGE" =~ @sha256:[a-f0-9]{64}$ ]] || { echo 'An immutable image digest is required.' >&2; exit 2; }
[[ $# -gt 0 ]] || { echo 'Supply an explicit command.' >&2; exit 2; }
[[ "$GITHUB_WORKSPACE" == /* && "$RUNNER_TEMP" == /* ]] || exit 2
# Pass only build context, never repository/package credentials to test code.
args=(--env "LUMYTE_CONTAINER_MODE=$mode" --rm --init --shm-size=1g -v "$GITHUB_WORKSPACE:$GITHUB_WORKSPACE"
      -v "$RUNNER_TEMP:$RUNNER_TEMP" -w "$GITHUB_WORKSPACE")
for name in LUMYTE_CI_IMAGE GITHUB_ENV GITHUB_OUTPUT GITHUB_WORKSPACE RUNNER_TEMP GITHUB_RUN_ID GITHUB_RUN_ATTEMPT \
    GITHUB_ACTIONS GITHUB_REPOSITORY RUNNER_ENVIRONMENT RUNNER_OS RUNNER_ARCH CI \
    LUMYTE_PREBUILT_CONSUMER LUMYTE_PREBUILT_ROOT \
    GPU_TEST_SHARD GPU_TEST_PROJECT GPU_TEST_EXCLUDE GPU_TEST_FILTER \
    LUMYTE_GPU_BACKEND LUMYTE_GRAPHICS_INTEGRATION_TESTS \
    RUSTFLAGS CARGO_ENCODED_RUSTFLAGS CARGO_PROFILE_RELEASE_LTO CFLAGS CXXFLAGS CC CXX AR LDFLAGS \
    LumyteBuildParleyNative LumyteBuildWgpuNative LumyteBuildUsvgNative \
    PREVIEW_COMMIT PREVIEW_HEAD_COMMIT PREVIEW_LABEL \
    LUMYTE_REQUIRE_SOFTWARE_WEBGPU LUMYTE_BROWSER_FLIGHT_RECORDER \
    LUMYTE_BROWSER_FLIGHT_RECORDER_SLOW_MS LUMYTE_ALLOW_KNOWN_BROWSER_TIMEOUT \
    LUMYTE_QUARANTINE_CONNECTED_PNG_TIMEOUT LUMYTE_BROWSER_PERF; do
    if [[ -v "$name" ]]; then args+=(-e "$name"); fi
done
docker run "${args[@]}" "$LUMYTE_CI_IMAGE" bash -euc '
    source tools/ci/container/workspace-ownership.sh
    source tools/setup/environment.sh
    /opt/lumyte/dev-env/mise-bin/mise trust "$GITHUB_WORKSPACE/mise.toml"
    source tools/setup/activate.sh
    # Prebuilt assets retain the producer package root; do not silently relocate it.
    export NUGET_PACKAGES="$GITHUB_WORKSPACE/artifacts/dev-env/nuget-packages"
    export LD_LIBRARY_PATH="$GITHUB_WORKSPACE/artifacts/dev-env/dxc/lib${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
    export MESA_SHADER_CACHE_DIR="$GITHUB_WORKSPACE/artifacts/dev-env/mesa-cache"
    if [[ "$LUMYTE_CONTAINER_MODE" == build ]]; then
        marker="$GITHUB_WORKSPACE/artifacts/dev-env/.image-dependencies-ready"
        if [[ ! -f "$marker" || "$(cat "$marker")" != "$LUMYTE_CI_IMAGE" ]]; then
            mkdir -p "$NUGET_PACKAGES"
            cp -a --update=none /opt/lumyte/dev-env/nuget-packages/. "$NUGET_PACKAGES/"
            # Legacy consumers still require runtime closures in the prebuilt archive.
            cp -a /opt/lumyte/dev-env/dxc "$GITHUB_WORKSPACE/artifacts/dev-env/"
            cp /opt/lumyte/dev-env/lavapipe.json "$GITHUB_WORKSPACE/artifacts/dev-env/lavapipe.json"
            printf "%s\n" "$LUMYTE_CI_IMAGE" > "$marker"
        fi
        cache=/opt/lumyte/prebuilt-cargo
        cargo_marker="$GITHUB_WORKSPACE/artifacts/dev-env/.image-cargo-ready"
        ready=0
        if [[ -f "$cache/native/manifest.json" ]]; then
            if [[ ! -f "$cargo_marker" || "$(cat "$cargo_marker")" != "$LUMYTE_CI_IMAGE" ]]; then
                compatible=1
                for profile in native browser; do
                    [[ -f "$cache/$profile/manifest.json" ]] || continue
                    result=0
                    python3 tools/ci/container/cargo-prebuilt.py seed "$cache/$profile" || result=$?
                    if [[ "$result" == 3 ]]; then compatible=0; break; fi
                    [[ "$result" == 0 ]] || exit "$result"
                done
                if [[ "$compatible" == 1 ]]; then
                    mkdir -p artifacts/wgpu-native
                    cp -a /opt/lumyte/prebuilt-wgpu-inputs/. artifacts/wgpu-native/
                    printf "%s\n" "$LUMYTE_CI_IMAGE" > "$cargo_marker"
                fi
            fi
            if [[ -f "$cargo_marker" && "$(cat "$cargo_marker")" == "$LUMYTE_CI_IMAGE" ]]; then ready=1; fi
        fi
        if [[ -n "${GITHUB_ENV:-}" ]]; then
            printf "LUMYTE_IMAGE_CARGO_CACHE_READY=%s\n" "$ready" >> "$GITHUB_ENV"
        fi
        export LUMYTE_PREINSTALLED_WASM_VERSION="$(dotnet --version)"
    fi
    if [[ -s /opt/lumyte/python-path ]]; then
        export LUMYTE_PYTHON="$(cat /opt/lumyte/python-path)"
        export LumyteParleyPythonPath="$LUMYTE_PYTHON"
    fi
    git config --global --add safe.directory "$GITHUB_WORKSPACE"
    "$@"
' lumyte-image "$@"

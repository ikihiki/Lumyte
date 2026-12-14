#!/usr/bin/env bash
# Standard Cargo must see unchanged dependencies/std as fresh on a new container.
set -euo pipefail
image="${1:?image}"; profile="${2:?native or browser}"; out="${3:?new evidence directory}"
repo="$(git rev-parse --show-toplevel)"
mkdir "$out"; out="$(cd "$out" && pwd)"
git archive HEAD | tar -xf - -C "$out"
docker run --rm --network none -v "$out:/snapshot:ro" "$image" bash -euc '
    command -v dbus-daemon
    command -v gdbus
    root=/home/runner/work/Lumyte/Lumyte
    mkdir -p "$root"
    cp -a /snapshot/. "$root/"
    cd "$root"
    source tools/setup/environment.sh
    /opt/lumyte/dev-env/mise-bin/mise trust "$root/mise.toml"
    source tools/setup/activate.sh
    export PATH="/opt/lumyte/cargo/bin:$PATH"
    export LUMYTE_PYTHON="$(cat /opt/lumyte/python-path)"
    export LumyteParleyPythonPath="$LUMYTE_PYTHON"
    mkdir -p artifacts/nuget /opt/lumyte/empty-feed
    export RestoreSources=/opt/lumyte/empty-feed NuGetAudit=false
    dotnet build build -c Release -p:UseSharedCompilation=false
    python3 tools/ci/container/cargo-prebuilt.py seed /opt/lumyte/prebuilt-cargo/native
    if [[ "$1" == browser ]]; then
        python3 tools/ci/container/cargo-prebuilt.py seed /opt/lumyte/prebuilt-cargo/browser
    fi
    mkdir -p artifacts/wgpu-native
    cp -a /opt/lumyte/prebuilt-wgpu-inputs/. artifacts/wgpu-native/
    CARGO_NET_OFFLINE=true python3 tools/ci/container/precompile-cargo.py "$1" --warm-only --logs /tmp/precompiled-smoke
    # The actual native producer suite needs a private bus, even with no CEF.
    # Keep this offline test in every image publication gate, not only fallback CI.
    cargo +1.99.1 test --locked --offline --release \
        --manifest-path src/UI/Lumyte.UI.WebView.Cef.Supervisor/Cargo.toml \
        --target-dir /tmp/cef-supervisor-smoke -- --test-threads=1
' precompiled-smoke "$profile"

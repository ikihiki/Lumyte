#!/usr/bin/env bash
# Real software-GPU execution, shader compilation and browser .NET/WebGPU checks.
set -euo pipefail
image="${1:?Usage: smoke-browser-gpu.sh IMAGE NEW_OUTPUT_DIRECTORY}"
out="${2:?Supply a new evidence directory}"
repo="$(git rev-parse --show-toplevel)"
mkdir "$out"
out="$(cd "$out" && pwd)"
git archive HEAD | tar -xf - -C "$out"
docker run --rm --network none --shm-size=1g -v "$out:/workspace" -w /workspace "$image" bash -euc '
    source tools/setup/environment.sh
    /opt/lumyte/dev-env/mise-bin/mise trust /workspace/mise.toml
    source tools/setup/activate.sh
    export XDG_RUNTIME_DIR=/tmp/lumyte-xdg
    mkdir -p "$XDG_RUNTIME_DIR"; chmod 700 "$XDG_RUNTIME_DIR"
    export RestoreSources=/opt/lumyte/empty-feed NuGetAudit=false
    mkdir -p "$RestoreSources" artifacts/nuget
    # Restrict only the native probe to the configured Lavapipe driver.
    VK_DRIVER_FILES="$LUMYTE_LAVAPIPE_ICD" vulkaninfo --summary
    cmake -S tools/setup/smoke -B artifacts/container-gpu-smoke -G Ninja
    cmake --build artifacts/container-gpu-smoke
    VK_DRIVER_FILES="$LUMYTE_LAVAPIPE_ICD" python3 - <<"PY"
import ctypes
library=ctypes.CDLL("/workspace/artifacts/container-gpu-smoke/liblumyte_setup_smoke.so")
assert library.lumyte_verify_vulkan() == 0, "Lavapipe transfer/readback failed"
print("PASS Lavapipe CPU device, buffer transfer and readback")
PY
    slangc tools/setup/smoke/shader.slang -target spirv -profile spirv_1_5 -entry main -stage compute -o artifacts/container-gpu-smoke/shader.spv
    slangc tools/setup/smoke/shader.slang -target dxil -profile sm_6_6 -entry main -stage compute -o artifacts/container-gpu-smoke/shader.dxil
    test -s artifacts/container-gpu-smoke/shader.spv
    test -s artifacts/container-gpu-smoke/shader.dxil
    echo "PASS Slang SPIR-V and DXIL compilation"
    "$CHROME" --version
    test -s "$(dirname "$CHROME")/libvk_swiftshader.so"
    test -s "$(dirname "$CHROME")/vk_swiftshader_icd.json"
    export LUMYTE_PYTHON="$(cat /opt/lumyte/python-path)"
    export LumyteParleyPythonPath="$LUMYTE_PYTHON"
    project=samples/Lumyte.Documentation.Runner
    dotnet restore "$project" -p:LumyteSamplePlatform=Browser --runtime browser-wasm --source "$RestoreSources" -p:NuGetAudit=false
    dotnet publish "$project" -c Release -m:1 -p:LumyteSamplePlatform=Browser --no-restore -p:UseSharedCompilation=false --output /workspace/artifacts/container-browser-publish
    LUMYTE_REQUIRE_SOFTWARE_WEBGPU=1 node tools/graphics/verify-browser.mjs /workspace/artifacts/container-browser-publish/wwwroot
    # Verify that the pinned Playwright wheel closure can be installed offline.
    python="$(cat /opt/lumyte/python-path)"
    "$python" -m venv /tmp/lumyte-playwright
    /tmp/lumyte-playwright/bin/python -m pip install --no-index --find-links /opt/lumyte/python-wheels playwright==1.58.0
    /tmp/lumyte-playwright/bin/python -c "from playwright.sync_api import sync_playwright; print(\"PASS offline Playwright import\")"
'
printf 'PASS offline browser .NET/WebGPU + Lavapipe environment; evidence: %s\n' "$out"

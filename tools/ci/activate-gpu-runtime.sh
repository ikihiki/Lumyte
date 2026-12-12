#!/usr/bin/env bash
# Source after normal tool activation, inside the selected host/container route.
lumyte_gpu_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd)"
python3 "$lumyte_gpu_root/tools/ci/gpu-runtime.py" --verify || return 1
export VK_DRIVER_FILES="$lumyte_gpu_root/artifacts/dev-env/gpu-runtime/lvp.json"
export LD_LIBRARY_PATH="$lumyte_gpu_root/artifacts/dev-env/gpu-runtime/lib${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
unset lumyte_gpu_root

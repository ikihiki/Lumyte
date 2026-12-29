#!/usr/bin/env bash
# BuildKit stage only; source and Cargo target paths match hosted CI.
set -euo pipefail
profile="${1:?native or browser}"
source_root="${2:?source snapshot path}"
root=/home/runner/work/Lumyte/Lumyte
mkdir -p "$root"
cp -a "$source_root/." "$root/"
cd "$root"
export PATH="/opt/lumyte/cargo/bin:$PATH"
source tools/setup/environment.sh
/opt/lumyte/dev-env/mise-bin/mise trust "$root/mise.toml"
source tools/setup/activate.sh
# Native keys include the engine bytes. Compile at the same canonical source path
# as consumers, rather than reusing an engine built under /source in prefetch.
dotnet build build -c Release -p:UseSharedCompilation=false
mkdir -p artifacts/nuget /opt/lumyte/native-tools
if [[ ! -s /opt/lumyte/python-path ]]; then
    dotnet run --project build -c Release --no-build --no-restore -- --target Setup --setup-tool wasm-python --repository-root /opt/lumyte/native-tools --python-path-file /opt/lumyte/python-path
fi
export LUMYTE_PYTHON="$(cat /opt/lumyte/python-path)"
if [[ "$profile" == browser ]]; then
    python3 tools/ci/container/cargo-prebuilt.py seed /opt/lumyte/prebuilt-cargo/native
fi
python3 tools/ci/container/precompile-cargo.py "$profile" --logs "/opt/lumyte/prebuilt-cargo-logs/$profile"
python3 tools/ci/container/cargo-prebuilt.py create "/opt/lumyte/prebuilt-cargo/$profile" --profile "$profile"
rm -rf "$root"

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
mkdir -p artifacts/nuget /opt/lumyte/native-tools
if [[ ! -s /opt/lumyte/python-path ]]; then
    dotnet run --project build -c Release --no-build --no-restore -- --target Setup --setup-tool wasm-python --repository-root /opt/lumyte/native-tools --python-path-file /opt/lumyte/python-path
fi
export LUMYTE_PYTHON="$(cat /opt/lumyte/python-path)"
if [[ -d /opt/lumyte/prebuilt-wgpu-inputs ]]; then
    mkdir -p artifacts/wgpu-native
    cp -a /opt/lumyte/prebuilt-wgpu-inputs/. artifacts/wgpu-native/
fi
if [[ "$profile" == browser ]]; then
    python3 tools/ci/container/cargo-prebuilt.py seed /opt/lumyte/prebuilt-cargo/native
fi
python3 tools/ci/container/precompile-cargo.py "$profile" --logs "/opt/lumyte/prebuilt-cargo-logs/$profile"
python3 tools/ci/container/cargo-prebuilt.py create "/opt/lumyte/prebuilt-cargo/$profile" --profile "$profile"
# Preserve verified third-party Wgpu sources/libclang inputs, never its staged binary.
if [[ "$profile" == native ]]; then
mkdir -p /opt/lumyte/prebuilt-notices
cp native/lumyte_text_parley/THIRD-PARTY-NOTICES.md /opt/lumyte/prebuilt-notices/parley.md
cp artifacts/text-parley/native/RUST-STANDARD-LIBRARY-NOTICES.html /opt/lumyte/prebuilt-notices/rust.html
mkdir -p /opt/lumyte/prebuilt-wgpu-inputs
for item in artifacts/wgpu-native/*; do
    case "$(basename "$item")" in target|*.so|*.dll|*.dylib|provenance.json|package) continue ;; esac
    cp -a "$item" /opt/lumyte/prebuilt-wgpu-inputs/
done
fi
rm -rf "$root"

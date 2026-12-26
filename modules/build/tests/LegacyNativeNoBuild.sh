#!/usr/bin/env bash
# Usage: LegacyNativeNoBuild.sh DOTNET BUILT_ROOT_RUNNER REPOSITORY CARGO_HOME RUSTUP_HOME
# Build the runner into an isolated --artifacts-path before running this harness.
set -euo pipefail
if [[ $# != 5 ]]; then
  echo 'Expected DOTNET RUNNER REPOSITORY CARGO_HOME RUSTUP_HOME' >&2
  exit 2
fi
dotnet=$1
runner=$2
repository=$3
prepared_cargo=$4
prepared_rustup=$5
fixture=$(mktemp -d "${TMPDIR:-/tmp}/lumyte-native-nobuild.XXXXXXXX")
trap 'rm -rf "$fixture"' EXIT
mkdir -p "$fixture/missing-cargo/bin" "$fixture/missing-rustup"
for name in rustup cargo rustc; do
  printf '#!/bin/sh\necho invoked >> "%s"\nexit 99\n' "$fixture/tool-invoked" > "$fixture/missing-cargo/bin/$name"
  chmod +x "$fixture/missing-cargo/bin/$name"
done
native() {
  "$dotnet" "$runner" --target Native --native-project "$repository/src/UI/Lumyte.UI.WebView.Cef.Supervisor/Native.proj" \
    --root "$repository" --repository-root "$repository" --native-items-file "$fixture/resolved.proj" "$@"
}
# Missing tools must fail before any compiler, installer, shim creation, or download.
if CARGO_HOME="$fixture/missing-cargo" RUSTUP_HOME="$fixture/missing-rustup" native --no-build true > "$fixture/missing-tools.log" 2>&1; then
  echo 'ERROR: cache-only Native unexpectedly accepted missing tools' >&2
  exit 1
fi
test ! -e "$fixture/tool-invoked"
grep -q 'already prepared Rust toolchain' "$fixture/missing-tools.log"
test -z "$(find "$fixture/missing-rustup" -mindepth 1 -print -quit)"
export CARGO_HOME="$prepared_cargo" RUSTUP_HOME="$prepared_rustup"
# Prepared tools and a unique configuration still must not compile on a cache miss.
if native --configuration "NoBuildCold$(basename "$fixture" | tr -cd '[:alnum:]')" --no-build true > "$fixture/cache-miss.log" 2>&1; then
  echo 'ERROR: cache-only Native unexpectedly compiled a missing artifact' >&2
  exit 1
fi
! grep -q 'Execute Build:' "$fixture/cache-miss.log"
! grep -q 'Running:.*cargo\|Running:.*rustc' "$fixture/cache-miss.log"
# Populate once normally, then prove NoBuild restores without a leaf execution.
native > "$fixture/cold.log" 2>&1
binary=$(python3 - "$fixture/resolved.proj" <<'PYTHON'
import sys, urllib.parse, xml.etree.ElementTree as ET
item = ET.parse(sys.argv[1]).find(".//LumyteResolvedNativeProperty[@Include='LumyteCefSupervisorPath']/Value")
if item is None: raise ValueError('Missing declared output property')
print(urllib.parse.unquote(item.text))
PYTHON
)
sha256sum "$binary" > "$fixture/checksum"
mode=$(stat -c '%a' "$binary")
rm "$binary"
native --no-build true > "$fixture/warm.log" 2>&1
grep -q 'Cache hit:' "$fixture/warm.log"
! grep -q 'Execute Build:' "$fixture/warm.log"
! grep -q 'Running:.*cargo\|Running:.*rustc' "$fixture/warm.log"
sha256sum -c "$fixture/checksum"
test "$(stat -c '%a' "$binary")" = "$mode"
test -x "$binary"
printf 'PASS: missing tools/cache miss never execute; warm declared Native restores identical executable bytes and mode.\n'

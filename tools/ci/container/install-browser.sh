#!/usr/bin/env bash
set -euo pipefail
metadata="$(dirname "$0")/chrome.json"
readarray -t spec < <(python3 - "$metadata" <<'PY'
import json,sys
s=json.load(open(sys.argv[1]))
for key in ('version','url','sha256'): print(s[key])
PY
)
version="${spec[0]}"; url="${spec[1]}"; checksum="${spec[2]}"
[[ "$(uname -m)" == x86_64 ]] || { echo 'Chrome for Testing image currently supports Linux x64 only.' >&2; exit 1; }
apt-get update -o APT::Update::Error-Mode=any
DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
    libnspr4 libnss3 libatk1.0-0t64 libatk-bridge2.0-0t64 libcups2t64 \
    libxkbcommon0 libxcomposite1 libxdamage1 libxfixes3 libxrandr2 libgbm1 \
    libpango-1.0-0 libcairo2 libasound2t64 libgtk-3-0t64 fonts-liberation
archive="$(mktemp --suffix=.zip)"
trap 'rm -f -- "$archive"' EXIT
curl --fail --location --retry 3 --proto '=https' --tlsv1.2 "$url" -o "$archive"
printf '%s  %s\n' "$checksum" "$archive" | sha256sum --check --strict
mkdir -p /opt/lumyte/chrome
unzip -q "$archive" -d /opt/lumyte/chrome
chrome=/opt/lumyte/chrome/chrome-linux64
"$chrome/chrome" --version | grep -F "$version"
for name in libvk_swiftshader.so vk_swiftshader_icd.json libvulkan.so.1; do test -s "$chrome/$name"; done
cp "$metadata" /opt/lumyte/chrome/provenance.json

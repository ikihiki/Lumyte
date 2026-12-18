#!/usr/bin/env bash
# Hosted Ubuntu already includes Chrome's OS libraries. Fetch only the
# verified browser from the same manifest as the full Browser build image.
set -euo pipefail
manifest=tools/ci/container/chrome.json
target="$(mktemp -d "$RUNNER_TEMP/documentation-chrome-XXXXXX")"
archive="$target/chrome.zip"
curl --fail --location --retry 3 --proto '=https' --tlsv1.2 --silent --show-error \
    "$(jq -er .url "$manifest")" -o "$archive"
printf '%s  %s\n' "$(jq -er .sha256 "$manifest")" "$archive" | sha256sum --check --strict
unzip -q "$archive" -d "$target"
browser="$target/chrome-linux64"
"$browser/chrome" --version | grep -F "$(jq -er .version "$manifest")"
for name in libvk_swiftshader.so vk_swiftshader_icd.json libvulkan.so.1; do test -s "$browser/$name"; done
if ! command -v xvfb-run >/dev/null || ! command -v xauth >/dev/null; then
    bash tools/setup/install-ci-runtime.sh native
fi
printf 'CHROME=%s/chrome\n' "$browser" >> "$GITHUB_ENV"

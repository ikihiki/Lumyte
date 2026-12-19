#!/usr/bin/env bash
# Hosted Ubuntu already includes Chrome's OS libraries. Fetch only the
# verified browser from the same manifest as the full Browser build image.
set -euo pipefail
manifest=tools/ci/container/chrome.json
# Node is provisioned by both documentation workflows; jq is not in the image.
manifest_value() {
    node -e '
        const value = JSON.parse(require("node:fs").readFileSync(process.argv[1], "utf8"))[process.argv[2]];
        if (typeof value !== "string" || !value.trim()) throw new Error("Invalid Chrome manifest field: " + process.argv[2]);
        process.stdout.write(value);
    ' "$manifest" "$1"
}
url="$(manifest_value url)"
sha256="$(manifest_value sha256)"
version="$(manifest_value version)"
target="$(mktemp -d "$RUNNER_TEMP/documentation-chrome-XXXXXX")"
archive="$target/chrome.zip"
curl --fail --location --retry 3 --proto '=https' --tlsv1.2 --silent --show-error \
    "$url" -o "$archive"
printf '%s  %s\n' "$sha256" "$archive" | sha256sum --check --strict
unzip -q "$archive" -d "$target"
browser="$target/chrome-linux64"
"$browser/chrome" --version | grep -F "$version"
for name in libvk_swiftshader.so vk_swiftshader_icd.json libvulkan.so.1; do test -s "$browser/$name"; done
if ! command -v xvfb-run >/dev/null || ! command -v xauth >/dev/null; then
    bash tools/setup/install-ci-runtime.sh native
fi
printf 'CHROME=%s/chrome\n' "$browser" >> "$GITHUB_ENV"

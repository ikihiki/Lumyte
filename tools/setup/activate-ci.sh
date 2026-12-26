#!/usr/bin/env bash
set -euo pipefail
if [[ -n "${LUMYTE_CI_IMAGE:-}" ]]; then
  export LUMYTE_ENV_ROOT=/opt/lumyte/dev-env
  printf 'LUMYTE_ENV_ROOT=%s\n' "$LUMYTE_ENV_ROOT" >> "$GITHUB_ENV"
fi
source tools/setup/environment.sh
"$LUMYTE_ENV_ROOT/mise-bin/mise" trust "$GITHUB_WORKSPACE/mise.toml"
source tools/setup/activate.sh
git config --global --add safe.directory "$GITHUB_WORKSPACE"
printf 'NUGET_PACKAGES=%s/artifacts/dev-env/nuget-packages\n' "$GITHUB_WORKSPACE" >> "$GITHUB_ENV"
environment="$RUNNER_TEMP/lumyte-job-env.sh"
printf 'source "$GITHUB_WORKSPACE/tools/setup/activate.sh"\nexport NUGET_PACKAGES="$GITHUB_WORKSPACE/artifacts/dev-env/nuget-packages"\n' > "$environment"
printf 'BASH_ENV=%s\n' "$environment" >> "$GITHUB_ENV"

#!/usr/bin/env bash
# Source inside the container before writes. Restore only this owned bind mount;
# do not traverse other filesystems or follow symlinks to external directories.
_lumyte_workspace_owner="$(stat -c '%u:%g' "$GITHUB_WORKSPACE")"
_lumyte_container_uid="$(id -u)"
_lumyte_restore_workspace_owner() {
    local status=$?
    trap - EXIT
    if [[ "$_lumyte_workspace_owner" != "$(id -u):$(id -g)" ]]; then
        if ! find "$GITHUB_WORKSPACE" -xdev -uid "$_lumyte_container_uid" \
            -exec chown --no-dereference -- "$_lumyte_workspace_owner" {} +; then
            echo 'Failed to restore runner ownership of container outputs.' >&2
            status=1
        fi
    fi
    exit "$status"
}
trap _lumyte_restore_workspace_owner EXIT

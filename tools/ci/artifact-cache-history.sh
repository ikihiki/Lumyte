#!/usr/bin/env bash
# Transport lookup order only; artifact compatibility remains the C# store's responsibility.
set -euo pipefail
: "${CACHE_PREFIX:?CACHE_PREFIX is required}"
: "${GITHUB_OUTPUT:?GITHUB_OUTPUT is required}"
[[ "$CACHE_PREFIX" =~ ^[a-zA-Z0-9_-]+$ ]] || { echo 'Invalid cache prefix.' >&2; exit 2; }
head=$(git rev-parse --verify HEAD)
history=$(git rev-list --topo-order "$head" --)
{
    printf 'head=%s\n' "$head"
    printf 'restore-keys<<CACHE_HISTORY_%s\n' "$head"
    while read -r commit; do
        [[ "$commit" =~ ^([0-9a-f]{40}|[0-9a-f]{64})$ ]] || exit 2
        printf '%s-%s-\n' "$CACHE_PREFIX" "$commit"
    done <<< "$history"
    printf 'CACHE_HISTORY_%s\n' "$head"
} >> "$GITHUB_OUTPUT"

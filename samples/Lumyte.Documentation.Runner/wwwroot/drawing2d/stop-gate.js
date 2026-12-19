// Close admission synchronously, then drain existing work exactly once.
export function createStopGate({ pending, seal, dispose }) {
    let stopping;
    return () => {
        if (stopping) return stopping;
        seal();
        stopping = Promise.resolve().then(pending).then(dispose);
        return stopping;
    };
}

// Recheck when a queued frame actually runs: reset/seek can pause meanwhile.
export function shouldAdvance(state, keyCount) {
    return Boolean(state?.Playing || keyCount > 0);
}

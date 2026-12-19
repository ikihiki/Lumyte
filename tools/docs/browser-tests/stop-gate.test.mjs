import assert from 'node:assert/strict';
import test from 'node:test';
import { createStopGate, shouldAdvance } from '../../../samples/Lumyte.Documentation.Runner/wwwroot/drawing2d/stop-gate.js';

test('stop closes admission immediately, drains active work, and disposes exactly once', async () => {
    const events = [];
    let release;
    const active = new Promise(resolve => { release = resolve; });
    const stop = createStopGate({
        seal: () => events.push('sealed'),
        pending: () => active,
        dispose: () => events.push('disposed'),
    });
    const first = stop();
    assert.deepEqual(events, ['sealed']);
    assert.equal(stop(), first);
    await Promise.resolve();
    assert.deepEqual(events, ['sealed']);
    release();
    await first;
    await stop();
    assert.deepEqual(events, ['sealed', 'disposed']);
});

test('a disposal failure is preserved for every stop caller, never retried in parallel', async () => {
    let disposals = 0;
    const stop = createStopGate({
        seal: () => {},
        pending: () => Promise.resolve(),
        dispose: () => { disposals++; throw new Error('release failed'); },
    });
    const first = stop();
    assert.equal(stop(), first);
    await assert.rejects(first, /release failed/u);
    await assert.rejects(stop(), /release failed/u);
    assert.equal(disposals, 1);
});

test('queued animation frames cannot redraw after reset pauses the current state', () => {
    assert.equal(shouldAdvance({ Playing: true }, 0), true);
    assert.equal(shouldAdvance({ Playing: false }, 0), false);
    assert.equal(shouldAdvance({ Playing: false }, 1), true);
    assert.equal(shouldAdvance(undefined, 0), false);
});

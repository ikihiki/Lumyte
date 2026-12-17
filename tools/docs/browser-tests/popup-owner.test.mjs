import assert from 'node:assert/strict';
import test from 'node:test';
import { activatePopupOwner } from './cases/popup-owner.mjs';

test('popup admission waits for DOM focus and managed activation after real input', async () => {
    const events = [];
    await activatePopupOwner({
        probe: 'probe',
        command: async (method, args) => events.push([method, args]),
        evaluate: async expression => expression.includes('getBoundingClientRect')
            ? {x:190,y:10,width:200,height:100} : events.push(['evaluate', expression]),
        until: async expression => events.push(['until', expression]),
    });
    assert.deepEqual(events.filter(([method]) => method === 'Input.dispatchMouseEvent').map(([, args]) => args.type), ['mousePressed', 'mouseReleased']);
    assert.deepEqual(events.slice(-2), [
        ['until', "document.hasFocus() && document.activeElement === document.querySelector('canvas')"],
        ['until', 'probe.IsPopupOwnerReady()'],
    ]);
});
test('popup activation rejects an offscreen owner instead of clicking elsewhere', async () => {
    await assert.rejects(activatePopupOwner({
        probe: 'probe', command: async () => {},
        evaluate: async expression => expression.includes('getBoundingClientRect') ? {width:0,height:0} : undefined,
        until: async () => assert.fail('must not wait for invalid owner'),
    }), /canvas must be visible/);
});

import assert from 'node:assert/strict';
import test from 'node:test';
import { verifySourceCopy } from './copy-source.mjs';

function fixture(status = 'コードをコピーしました。') {
    const calls = [];
    return {
        calls,
        async call(method, args) { calls.push([method, args]); },
        async wait(expression) { calls.push(['wait', expression]); },
        async evaluate(expression) {
            if (expression === 'location.origin') return 'http://127.0.0.1:1234';
            if (expression.includes('getBoundingClientRect')) return { x: 20, y: 30, width: 10, height: 10 };
            if (expression === "document.querySelector('.example-status').textContent") return status;
            if (expression === 'navigator.clipboard.readText()' || expression.includes('.example-code code')) return 'original C# source';
        },
    };
}
test('copy verification uses focus and trusted input, then reads the actual clipboard', async () => {
    const page = fixture();
    await verifySourceCopy(page);
    assert.deepEqual(page.calls.filter(([method]) => method === 'Input.dispatchMouseEvent').map(([, args]) => args.type), ['mousePressed', 'mouseReleased']);
    assert.deepEqual(page.calls.at(-1), ['Emulation.setFocusEmulationEnabled', { enabled: false }]);
    assert.ok(page.calls.some(([method, expression]) => method === 'wait' && expression === 'document.hasFocus()'));
});
test('copy rejection reports application status and always restores focus emulation', async () => {
    const page = fixture('コピーできませんでした。');
    await assert.rejects(verifySourceCopy(page), /Copy source code failed: コピーできませんでした/);
    assert.deepEqual(page.calls.at(-1), ['Emulation.setFocusEmulationEnabled', { enabled: false }]);
});

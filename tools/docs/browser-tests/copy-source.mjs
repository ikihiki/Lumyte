import assert from 'node:assert/strict';

/** Verify the real clipboard operation using a focused page and a trusted click. */
export async function verifySourceCopy({ call, evaluate, wait }) {
    await call('Browser.grantPermissions', { origin: await evaluate('location.origin'), permissions: ['clipboardReadWrite', 'clipboardSanitizedWrite'] });
    await call('Page.bringToFront');
    await call('Emulation.setFocusEmulationEnabled', { enabled: true });
    try {
        await evaluate("document.querySelector('.example-header button').scrollIntoView({block:'center',behavior:'instant'})");
        await wait('document.hasFocus()', 'focused document for clipboard');
        const point = await evaluate("(() => { const r = document.querySelector('.example-header button').getBoundingClientRect(); return {x:r.x+r.width/2,y:r.y+r.height/2,width:r.width,height:r.height}; })()");
        assert.ok(point.width > 0 && point.height > 0, 'Copy button must be visible');
        for (const type of ['mousePressed', 'mouseReleased']) {
            await call('Input.dispatchMouseEvent', { type, x: point.x, y: point.y, button: 'left', clickCount: 1 });
        }
        await wait("document.querySelector('.example-status').textContent.length > 0", 'copy source response');
        const status = await evaluate("document.querySelector('.example-status').textContent");
        assert.ok(status.includes('コピーしました'), 'Copy source code failed: ' + status);
        assert.equal(await evaluate('navigator.clipboard.readText()'), await evaluate("document.querySelector('.example-code code').textContent"), 'Copy must include the complete original code');
    } finally {
        await call('Emulation.setFocusEmulationEnabled', { enabled: false });
    }
}

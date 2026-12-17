import assert from 'node:assert/strict';

/** Activate the real canvas owner and wait for its managed window snapshot. */
export async function activatePopupOwner({ command, evaluate, until, probe }) {
    await command('Page.bringToFront');
    await evaluate("document.querySelector('canvas').focus({preventScroll:true})");
    const point = await evaluate(`(() => {
        const r = document.querySelector('canvas').getBoundingClientRect();
        const left = Math.max(0, r.left), right = Math.min(innerWidth, r.right);
        const top = Math.max(0, r.top), bottom = Math.min(innerHeight, r.bottom);
        return {x:right-Math.min(10,(right-left)/2),y:top+Math.min(10,(bottom-top)/2),width:right-left,height:bottom-top};
    })()`);
    assert.ok(point.width > 0 && point.height > 0, 'Popup owner canvas must be visible');
    for (const type of ['mousePressed', 'mouseReleased']) {
        await command('Input.dispatchMouseEvent', { type, x: point.x, y: point.y, button: 'left', buttons: type === 'mousePressed' ? 1 : 0, clickCount: 1 });
    }
    await until("document.hasFocus() && document.activeElement === document.querySelector('canvas')");
    await until(`${probe}.IsPopupOwnerReady()`);
}

import assert from 'node:assert/strict';

// Same checks run in the full suite and the focused local reproduction.
export async function verifyObservatory({ origin, call, evaluate, wait, ready, capture, state, move }) {
    await call('Page.navigate', { url: origin + '/guides/ui/charts/observatory/' });
    await wait("document.querySelector('#example-shop-observatory button[data-example-src]')", 'observatory launcher');
    const run = "document.querySelector('#example-shop-observatory button[data-example-src]')";
    await evaluate(run + '.click()');
    await ready(0);
    const frame = "document.querySelector('iframe')";
    const doc = frame + '.contentDocument';
    const current = frame + '.contentWindow.documentationState';
    assert.equal((await state(0)).Playing, true, 'streaming starts automatically');
    await seek(0);
    assert.match((await state(0)).Caption, /Samples=1(?: |$)/u);
    await evaluate(doc + ".querySelector('.timeline button:nth-child(2)').click()");
    await wait(`${current}.Position >= 1 && /Samples=[2-9]/.test(${current}.Caption)`, 'streaming appends while playing');
    await seek(10);
    assert.match((await state(0)).Caption, /Samples=11(?: |$)/u);
    await seek(0);
    assert.match((await state(0)).Caption, /Samples=1(?: |$)/u);
    await evaluate(doc + ".querySelector('.timeline input').value = '480'; " + doc + ".querySelector('.timeline input').dispatchEvent(new Event('input'))");
    await wait(`${current}.Position === 480 && !${current}.Playing`, 'pause streaming for incident inspection');
    const initial = await state(0);
    assert.equal(initial.X, 480);
    assert.equal(initial.Y, 900);
    assert.equal(initial.Playing, false);
    const before = await capture(0, 'observatory-initial');
    async function seek(time) {
        await evaluate(`(() => { const input = ${doc}.querySelector('.timeline input'); input.value = '${time}'; input.dispatchEvent(new Event('input')); })()`);
        await wait(`${current}.Position === ${time} && !${current}.Playing`, 'observatory seek ' + time);
    }
    await seek(720);
    const recovered = await capture(0, 'observatory-recovered');
    let changed = 0;
    for (let y = 2; y < 178; y += 3) {
        for (let x = 2; x < 318; x += 3) {
            if (before(x, y).some((value, channel) => Math.abs(value - recovered(x, y)[channel]) > 20)) changed++;
        }
    }
    assert.ok(changed > 8, 'current-value cards and logs must visibly change after seek');
    await evaluate(doc + ".querySelector('.motion-option input').click()");
    await wait(`${current}.Y === 180`, 'observatory common focused range');
    await capture(0, 'observatory-focused');
    const revision = (await state(0)).Revision;
    await move(0, 100, 65);
    await wait(`${current}.Revision > ${revision}`, 'observatory actual pointer cursor');
    await evaluate(doc + ".querySelector('.timeline select').value = '2'; " + doc + ".querySelector('.timeline select').dispatchEvent(new Event('change'))");
    assert.equal((await state(0)).Position, 720, 'speed changes must not seek');
    await evaluate(doc + ".querySelector('.timeline button:nth-child(2)').click()");
    await wait(`${current}.Playing && ${current}.Position > 720`, 'observatory playback');
    await seek(900);
    assert.equal((await state(0)).Playing, false);
    await evaluate(doc + ".querySelector('.timeline button:nth-child(2)').click()");
    await wait(`${current}.Playing && ${current}.Position < 10`, 'observatory explicit restart from end');
    await evaluate(run + '.click()');
    await ready(0);
    await wait(`${current}.Position < 5 && ${current}.Y === 900 && ${current}.Playing`, 'observatory independent reset');
    await evaluate("document.querySelector('#example-shop-observatory .example-stop').click()");
    await wait("!document.querySelector('#example-shop-observatory iframe')", 'observatory stop disposes session');
    console.log('PASS: observatory Wasm pixels, seek, speed, playback, common range, cursor, reset and stop');
}

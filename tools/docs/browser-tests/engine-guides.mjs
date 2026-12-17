import assert from 'node:assert/strict';

// Use the same published .NET examples and real input path as the reader.
export async function verifyEngineGuides({ origin, call, evaluate, wait, ready, click, move, capture, state }) {
    async function open(route, id) {
        await call('Page.navigate', { url: origin + '/guides/' + route + '/' });
        await wait(`document.querySelector('#example-${id} .example-header')`, route, origin + '/guides/' + route + '/');
        await evaluate(`document.querySelector('#example-${id} button[data-example-src]').click()`);
        await ready(0);
    }
    const current = "document.querySelector('.example iframe')?.contentWindow?.documentationState";
    const canvas = "document.querySelector('.example iframe').contentDocument.querySelector('canvas')";
    await open('game/overview', 'coin-run');
    assert.match((await state(0)).Caption, /0 \/ 5/);
    const first = await capture(0, 'coin-run');
    assert.ok(first(55, 64)[0] > 180, 'The first coin is gold');
    await evaluate(canvas + '.focus()');
    const arrow = { key: 'ArrowRight', code: 'ArrowRight', windowsVirtualKeyCode: 39 };
    await call('Input.dispatchKeyEvent', { type: 'keyDown', ...arrow });
    await wait(current + '.X > 162', 'Move using arrow key');
    await call('Input.dispatchKeyEvent', { type: 'keyUp', ...arrow });
    await click(0, 'canvas', 300, 14);
    await wait(current + '.Caption.includes("一時停止中")', 'Pause');
    const paused = await state(0);
    await move(0, 52, 64);
    await wait(current + '.Frames > ' + paused.Frames, 'Pointer dispatched during pause');
    assert.equal((await state(0)).X, paused.X);
    await click(0, 'canvas', 300, 14);
    await wait(current + '.Caption.includes("矢印")', 'Resume');
    let count = 0;
    for (const [x, y] of [[52,64], [166,48], [268,73], [228,140], [96,132]]) {
        await click(0, 'canvas', x, y);
        await wait(`${current}.Caption.includes('${++count} / 5')`, 'Coin ' + count);
    }
    assert.match((await state(0)).Caption, /クリア/);
    await capture(0, 'coin-run-clear');
    await click(0, 'canvas', 160, 96);
    await wait(current + '.Caption.includes("0 / 5")', 'Restart');
    assert.equal((await state(0)).X, 160);

    await open('graphics/drawing2d/paint', 'paint');
    await click(0, 'canvas', 280, 90);
    await wait(current + '.Caption.includes("Orange")', 'Click changes fill');
    const painted = await capture(0, 'paint');
    assert.ok(painted(276, 90)[0] > 200 && painted(276, 90)[2] < 50, 'Size and paint both change');

    await open('animation/easing', 'race');
    await move(0, 160, 90);
    await wait(`${current}.X < 160 && ${current}.Y > 160`, 'Scrub to midpoint');
    await capture(0, 'easing');
    await click(0, 'canvas', 160, 90);
    await wait(current + '.Playing', 'Animation started');
    await wait(`!${current}.Playing && ${current}.X === 296 && ${current}.Y === 296`, 'Animation finished');

    await call('Page.navigate', { url: origin + '/interactive/audio/browser/index.html' });
    async function press(id) {
        await wait(`document.querySelector('#${id}:enabled')`, 'Audio ' + id + ' ready', origin + '/interactive/audio/browser/');
        const point = await evaluate(`(() => {
            const rect = document.getElementById('${id}').getBoundingClientRect();
            return { x: rect.x + rect.width / 2, y: rect.y + rect.height / 2 };
        })()`);
        await call('Input.dispatchMouseEvent', { type: 'mouseMoved', ...point });
        for (const type of ['mousePressed', 'mouseReleased']) {
            await call('Input.dispatchMouseEvent', { type, ...point, button: 'left', clickCount: 1 });
        }
    }
    await press('loop');
    for (const [id, label] of [['play','再生中'], ['pause','一時停止中'], ['play','再生中'], ['stop','停止']]) {
        await press(id);
        await wait(`document.querySelector('#state').textContent === '${label}'`, 'Audio ' + id);
    }
    await press('loop');
    await press('play');
    await wait("document.querySelector('#state').textContent === '再生終了'", 'Audio completed');
    await wait("document.querySelector('#start:enabled')", 'Audio verification ready');
    await call('Runtime.evaluate', { expression: "document.getElementById('start').click()", userGesture: true });
    assert.equal(await evaluate("document.getElementById('state').textContent"), '停止', 'The verifier closes the player');
    await wait("document.querySelector('#result').dataset.result", 'Web Audio contract after manual playback');
    assert.equal(await evaluate("document.querySelector('#result').dataset.result"), 'passed', await evaluate("document.querySelector('#result').textContent"));
    console.log('PASS: coin run, paint, easing and Web Audio player');
}

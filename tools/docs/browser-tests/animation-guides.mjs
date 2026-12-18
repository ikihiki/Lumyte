import assert from 'node:assert/strict';

// Seek from zero to the documented comparison time, then switch at that time.
const comparisons = [
    ['keyframes', 1, 160, 56, 160, 112],
    ['hold', 0.5, 108, 1, 56, 1],
    ['timing', 1, 0.5, 0.5, 0.5, 1.1],
    ['path', 1, 160, 46, 160, 136],
    ['hermite', 1, 160, 100, 160, 50],
    ['rotation', 1, 1, 0, -1, 0],
    ['remap', 1.5, 160, 160, 280, 160],
    ['blend', 1, 160, 90, 160, 64],
    ['sequence', 0.5, 120, 0, 120, 56],
    ['stagger', 0.75, 90, 90, 90, 30],
    ['reverse', 1.25, 100, 0, 220, 0],
];

const scenarios = {
    'channels': [
        ['0.5 秒進める', '位置', '50'],
        ['0.5 秒進める', '表示', '到着'],
        ['別のキーで読む', '位置', 'なし'],
    ],
    'fill': [
        ['0.5 秒進める', 'Hold', '50'],
        ['0.5 秒進める', 'Release', '100'],
        ['同じ時刻で更新', 'Release', 'なし'],
        ['0.5 秒進める', 'Hold', '100'],
    ],
    'markers': [
        ['1 秒進める', '今回の合図', '0:左、0:右'],
        ['1 秒進める', '今回の合図', '1:左、1:右'],
        ['0.5 秒へシーク', '今回の合図', 'なし'],
        ['0.5 秒進める', '今回の合図', '0:右'],
    ],
    'controls': [
        ['0.5 秒進める', '出力', '25'],
        ['一時停止', '状態', 'Paused'],
        ['0.5 秒進める', '出力', '25'],
        ['再生', '状態', 'Playing'],
        ['2 倍速', '出力', '25'],
        ['0.5 秒進める', '出力', '75'],
        ['中断', '出力', 'なし'],
        ['停止', '状態', 'Stopped'],
    ],
    'loop': [
        ['0.5 秒進める', '今回完了', 'いいえ'],
        ['0.5 秒進める', '今回完了', 'はい'],
        ['0.5 秒進める', '今回完了', 'いいえ'],
    ],
    'transitions': [
        ['移動とジャンプ', '状態', '空中'],
        ['1 秒進める', '状態', '待機'],
        ['再判定', '状態', '歩行'],
        ['移動を切替', '状態', '待機'],
    ],
    'state-events': [
        ['0.75 秒進める', '今回の合図', '空中・着地 0.75 秒'],
        ['0.25 秒進める', '今回の遷移', '待機 1.00 秒'],
        ['0.25 秒進める', '今回の合図', 'なし'],
    ],
};

export async function verifyAnimationGuides({ origin, call, evaluate, wait, ready, capture, state }) {
    const base = origin + '/guides/animation/';
    await call('Page.navigate', { url: origin + '/features/animation/player/?from=old#example-player' });
    await wait("location.pathname === '/guides/animation/player/' && document.querySelector('#example-player')",
        'Legacy player', base + 'player/');
    assert.equal(await evaluate('location.search + location.hash'), '?from=old#example-player');
    await call('Page.navigate', { url: base });
    await wait("document.querySelector('article input[type=search]') && document.readyState === 'complete'", 'Animation index', base);
    if (process.argv.includes('--capture-previews')) {
        await wait("Array.from(document.querySelectorAll('.drawing-grid img')).filter(i => i.naturalWidth > 0).length === 13",
            'Animated lesson posters');
    }
    assert.equal(await evaluate("document.querySelectorAll('.drawing-grid li').length"), 22);
    assert.equal(await evaluate("document.querySelectorAll('.drawing-note').length"), 9);
    assert.equal(await evaluate("document.querySelectorAll('article iframe').length"), 0);
    await evaluate(`(() => {
        const filter = document.querySelector('article input[type=search]');
        filter.value = '逆再生';
        filter.dispatchEvent(new Event('input'));
    })()`);
    assert.deepEqual(await evaluate("Array.from(document.querySelectorAll('.drawing-grid li:not([hidden]) a'), a => a.pathname)"),
        ['/guides/animation/reverse/index.html']);

    const frame = "document.querySelector('.example iframe')";
    const doc = frame + '.contentDocument';
    const current = frame + '.contentWindow.documentationState';
    const run = "document.querySelector('.example button[data-example-src]').click()";
    async function open(slug, id = slug) {
        const url = base + slug + '/';
        await call('Page.navigate', { url });
        await wait(`document.querySelector('#example-${id} details.guide-source') && document.readyState === 'complete'`, slug, url);
        assert.equal(await evaluate("document.querySelectorAll('.example').length"), 1, slug);
        assert.equal(await evaluate("document.querySelector('details.guide-source').open"), false);
        await evaluate("document.querySelector('.guide-source summary').click()");
        assert.equal(await evaluate("document.querySelectorAll('.guide-source pre').length"), 1);
        await evaluate("document.querySelector('.guide-source summary').click()");
        await evaluate(run);
    }
    function assertFrame(snapshot, time, x, y, label) {
        assert.equal(snapshot.Playing, false, label);
        assert.equal(snapshot.Position, time, label);
        assert.ok(Math.abs(snapshot.X - x) < 0.001 && Math.abs(snapshot.Y - y) < 0.001,
            label + ': ' + JSON.stringify(snapshot));
    }
    const bar = doc + ".querySelector('.timeline')";
    const slider = bar + ".querySelector('input')";
    async function checkStart(slug) {
        const snapshot = await state(0);
        assert.equal(snapshot.Playing, false, slug);
        assert.equal(snapshot.Position, 0, slug);
        assert.equal(await evaluate(slider + '.valueAsNumber'), 0, slug);
        assert.equal(await evaluate(bar + ".querySelector('span').textContent"), '0.00 秒', slug);
        return snapshot;
    }
    async function seek(slug, time) {
        await evaluate(`(() => {
            const control = ${slider};
            control.value = '${time}';
            control.dispatchEvent(new Event('input'));
        })()`);
        await wait(`${current}.Position === ${time}`, slug + ': seek');
        return state(0);
    }
    for (const [slug, time, x, y, otherX, otherY] of comparisons) {
        await open(slug);
        await ready(0);
        const start = await checkStart(slug);
        const initial = await seek(slug, time);
        assertFrame(initial, time, x, y, slug);
        const option = doc + ".querySelector('.motion-option input')";
        const before = await capture(0, 'motion-' + slug);
        await evaluate(option + '.click()');
        await wait(`${current}.Revision > ${initial.Revision}`, slug + ': switch');
        assertFrame(await state(0), time, otherX, otherY, slug);
        const after = await capture(0, 'motion-' + slug + '-comparison');
        let changed = 0;
        for (let j = 2; j < 180; j += 3) {
            for (let i = 2; i < 320; i += 3) {
                const pixel = after(i, j);
                if (before(i, j).some((c, k) => Math.abs(c - pixel[k]) > 20)) changed++;
            }
        }
        assert.ok(changed > 8, slug + ': comparison must change the drawing');
        await seek(slug, 0.25);
        await evaluate(bar + ".querySelector('button:nth-child(2)').click()");
        await wait(current + '.Position > 0.25', slug + ': play');
        await evaluate(run);
        await wait(`!${option}.checked && !${current}.Playing && ${current}.Position === 0`, slug + ': reset');
        assertFrame(await checkStart(slug), 0, start.X, start.Y, slug);
    }

    const { identifier } = await call('Page.addScriptToEvaluateOnNewDocument', {
        source: `Object.defineProperty(navigator, 'gpu', {
            value: (location.pathname === '/guides/animation/player/'
                || new URLSearchParams(location.search).get('example') === 'features/animation/player.md#player')
                ? { requestAdapter: async () => { globalThis.adapterRequested = true; return null; } }
                : undefined,
            configurable: true,
        });`,
    });
    try {
        for (const slug of ['player', 'easing', ...comparisons.map(([name]) => name)]) {
            await open(slug, slug === 'easing' ? 'race' : slug);
            await ready(0);
            const svg = doc + ".querySelector('svg')";
            assert.ok(await evaluate(`${svg}?.childElementCount > 0 && !${doc}.querySelector('canvas')`), slug);
            if (slug === 'player') assert.ok(await evaluate('globalThis.adapterRequested'), 'Missing adapter fallback');
            const start = await checkStart(slug);
            const pair = comparisons.find(([name]) => name === slug);
            if (!pair) {
                await seek(slug, 0.25);
                await evaluate(run);
                await wait(current + '.Position === 0', slug + ': SVG reset');
                assertFrame(await checkStart(slug), 0, start.X, start.Y, slug);
                continue;
            }
            const [, time, x, y, otherX, otherY] = pair;
            const initial = await seek(slug, time);
            assertFrame(initial, time, x, y, slug);
            const before = await evaluate(svg + '.outerHTML');
            await evaluate(doc + ".querySelector('.motion-option input').click()");
            await wait(`${current}.Revision > ${initial.Revision}`, slug + ': SVG switch');
            assertFrame(await state(0), time, otherX, otherY, slug);
            assert.notEqual(await evaluate(svg + '.outerHTML'), before, slug + ': SVG changed');
            await evaluate(run);
            await wait(current + '.Position === 0', slug + ': SVG reset');
            assertFrame(await checkStart(slug), 0, start.X, start.Y, slug);
        }
        for (const [slug, steps] of Object.entries(scenarios)) {
            await open(slug);
            await wait(`${frame}?.contentWindow?.signalDocumentationState?.Values`, slug + ': values');
            assert.ok(await evaluate(frame + '.contentWindow.navigator.gpu === undefined'));
            for (const [action, label, expected] of steps) {
                const actual = await evaluate(`(async () => {
                    const w = ${frame}.contentWindow;
                    w.document.querySelector('button[data-action="${action}"]').click();
                    await w.documentationPending;
                    return w.signalDocumentationState.Values["${label}"];
                })()`);
                assert.equal(actual, expected, slug + ': ' + action);
            }
            console.log('Animation signals:', slug, steps.length);
        }
    } finally {
        await call('Page.removeScriptToEvaluateOnNewDocument', { identifier });
    }
}

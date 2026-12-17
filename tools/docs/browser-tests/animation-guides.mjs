import assert from 'node:assert/strict';

// Initial sample time, then the pair of values before and after switching.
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
    assert.equal(await evaluate("document.querySelectorAll('.motion-steps').length"), 9);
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
    for (const [slug, time, x, y, otherX, otherY] of comparisons) {
        await open(slug);
        await ready(0);
        const initial = await state(0);
        assertFrame(initial, time, x, y, slug);
        const option = doc + ".querySelector('.motion-option input')";
        const bar = doc + ".querySelector('.timeline')";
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
        await evaluate(`(() => {
            const slider = ${bar}.querySelector('input');
            slider.value = '0.25';
            slider.dispatchEvent(new Event('input'));
        })()`);
        await wait(current + '.Position === 0.25', slug + ': seek');
        await evaluate(bar + ".querySelector('button:nth-child(2)').click()");
        await wait(current + '.Position > 0.25', slug + ': play');
        await evaluate(run);
        await wait(`!${option}.checked && !${current}.Playing && ${current}.Position === ${time}`, slug + ': reset');
        assertFrame(await state(0), time, x, y, slug);
    }

    // A tablet may advertise WebGPU even when creating a device would fail.
    // Keep the initial load pending through two real taps, then exercise
    // reset and explicit stop/restart on the same button.
    const viewport = await evaluate('({width: innerWidth, height: innerHeight, deviceScaleFactor: devicePixelRatio, mobile: false})');
    await call('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 });
    try {
        const url = base + 'player/';
        await call('Page.navigate', { url });
        const button = "document.querySelector('.example button[data-example-src]')";
        await wait("document.readyState === 'complete' && document.querySelector('#example-player .guide-source')", 'Tablet player', url);
        const tap = async () => {
            const point = await evaluate(`(() => {
                const el = ${button};
                el.scrollIntoView({block:'center', behavior:'instant'});
                const r = el.getBoundingClientRect();
                return { x: r.x + r.width / 2, y: r.y + r.height / 2 };
            })()`);
            await call('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [point] });
            await call('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
        };
        assert.ok(await evaluate('navigator.maxTouchPoints > 0'));
        await evaluate(`(() => {
            const load = window.lumytePreviewRuntime;
            const gate = new Promise(resolve => { window.finishLoading = resolve; });
            window.loadCount = 0;
            window.lumytePreviewRuntime = async () => {
                window.loadCount++;
                await gate;
                return load();
            };
        })()`);
        await tap();
        await wait(`${button}.disabled && window.loadCount === 1`, 'Tablet loading');
        await tap();
        await evaluate('window.finishLoading()');
        await ready(0);
        assert.equal(await evaluate('window.loadCount'), 1);
        assert.equal(await evaluate("document.querySelectorAll('.example iframe').length"), 1);
        assert.ok(await evaluate(doc + ".querySelector('svg circle') !== null"));
        assert.equal(await evaluate(frame + '.contentWindow.documentationCanvasAudit.webgpu'), 0);
        await evaluate(`window.savedMotion = ${frame}; ${doc}.querySelector('.timeline button:nth-child(2)').click()`);
        await wait(`${current}.Position > 0 && Number(${doc}.querySelector('svg circle:last-of-type').getAttribute('cx')) > 40`,
            'Play on tablet');
        await tap();
        await wait(`!${button}.disabled && ${current}.Position === 0 && !${current}.Playing`, 'Tablet reset');
        assert.ok(await evaluate(`window.savedMotion === ${frame}`));
        assert.equal(await evaluate(doc + ".querySelector('svg circle[r=\"32\"]')?.getAttribute('cx')"), '40');
        await evaluate("document.querySelector('.example-stop').click()");
        await wait(`!${frame} && !${button}.disabled`, 'Tablet stop');
        await tap();
        await ready(0);
        assert.ok(await evaluate(`window.savedMotion !== ${frame}`));
        await call('Emulation.setDeviceMetricsOverride', {width:320, height:844, deviceScaleFactor:2, mobile:true});
        await wait(`${frame}.clientWidth < 320 && ${doc}.documentElement.scrollWidth <= ${frame}.clientWidth`, 'Narrow player');
    } finally {
        await call('Emulation.setDeviceMetricsOverride', viewport);
        await call('Emulation.setTouchEmulationEnabled', { enabled: false });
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
            const pair = comparisons.find(([name]) => name === slug);
            if (!pair) continue;
            const [, time, x, y, otherX, otherY] = pair;
            const initial = await state(0);
            assertFrame(initial, time, x, y, slug);
            const before = await evaluate(svg + '.outerHTML');
            await evaluate(doc + ".querySelector('.motion-option input').click()");
            await wait(`${current}.Revision > ${initial.Revision}`, slug + ': SVG switch');
            assertFrame(await state(0), time, otherX, otherY, slug);
            assert.notEqual(await evaluate(svg + '.outerHTML'), before, slug + ': SVG changed');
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

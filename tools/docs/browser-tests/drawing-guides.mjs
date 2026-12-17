import assert from 'node:assert/strict';
import { writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { PNG } from 'pngjs';

const cases = [
    ['paint', 'radius', '48'],
    ['strokes', 'lineWidth', '34'],
    ['curves', 'controlY', '160'],
    ['paths', 'rule', 'NonZero'],
    ['gradients', 'midpoint', '0.2f'],
    ['transform', 'degrees', '90'],
    ['clip', 'offsetX', '80'],
    ['layers', 'mode', 'Multiply'],
];

export async function verifyDrawingGuides({ origin, call, evaluate, wait, output }, codeOnly = false) {
    const base = origin + '/guides/graphics/drawing2d/';
    const code = "document.querySelector('.pg-source code').textContent";
    const canvas = "document.querySelector('.pg-stage canvas')";
    const idle = `!document.querySelector('.pg-stage').hasAttribute('aria-busy') && !${canvas}.hidden`;
    const sources = {};
    async function screenshot() {
        const clip = await evaluate(`(async () => {
            const canvas = ${canvas};
            canvas.scrollIntoView({block:'center', behavior:'instant'});
            await new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)));
            const {left, top, width, height} = canvas.getBoundingClientRect();
            return { x: Math.round(left + scrollX), y: Math.round(top + scrollY), width, height, scale: 1 };
        })()`);
        const { data } = await call('Page.captureScreenshot', { format:'png', fromSurface:true, clip });
        return Buffer.from(data, 'base64');
    }

    if (!codeOnly) {
        await call('Page.navigate', { url: origin + '/guides/graphics/' });
        const gallery = "document.querySelectorAll('article .drawing-grid a')";
        await wait(gallery + '.length', 'Drawing gallery', origin + '/guides/graphics/');
        assert.deepEqual(await evaluate(`Array.from(${gallery}, a => a.pathname.split('/').at(-2))`), cases.map(([slug]) => slug));
        if (process.argv.includes('--capture-previews')) {
            await wait(`Array.from(${gallery}).every(a => a.querySelector('img')?.naturalWidth === 320)`, 'Published drawing frames');
        }
        assert.equal(await evaluate('globalThis.documentationDeviceCount || 0'), 0, 'Gallery must not start a GPU');
    }

    if (codeOnly) await call('Emulation.setDeviceMetricsOverride', {width:320,height:800,deviceScaleFactor:1,mobile:true});
    for (const [slug, key, token] of cases) {
        const url = base + slug + '/';
        await call('Page.navigate', { url: url + '#playground' });
        await wait("document.querySelector('.playground > button, .pg-stage canvas')", slug + ' controls', url);
        await evaluate("document.querySelector('.playground > button')?.click()");
        await wait(canvas, slug + ' generated editor');
        const original = await evaluate(code);
        assert.doesNotMatch(original, /__LUMYTE_|DrawingExample2D/);
        assert.match(original, /canvas\./);
        if (!codeOnly) {
            await evaluate("document.querySelector('.pg-reset').click()");
            await wait(idle, slug + ' start');
        }
        const before = codeOnly ? null : await screenshot();
        await evaluate(`(() => {
            const field = document.getElementById('pg-${key}');
            const edit = value => {
                field.value = value;
                field.dispatchEvent(new Event(field.type === 'range' ? 'input' : 'change'));
            };
            if (field.type === 'range') edit(field.min);
            edit('${token.replace(/f$/, '')}');
        })()`);
        const changed = await evaluate(code);
        assert.notEqual(original, changed, slug);
        assert.ok(changed.includes(key + ' = ') && changed.includes(token + ';'), slug + ' edited source: ' + changed);
        await evaluate("document.querySelector('.pg-toolbar button:nth-of-type(2)').click()");
        const full = await evaluate(code);
        assert.match(full, /return new DrawingExample2D/);
        assert.ok(full.includes(token + ';') && !full.includes('__LUMYTE_'), slug);
        await evaluate("document.querySelector('.pg-toolbar button').click()");
        if (codeOnly) {
            await wait("document.querySelector('.pg-start').disabled", slug + ' code-only mode');
            assert.equal(await evaluate(canvas + '.hidden'), true);
            const overflow = await evaluate(`Array.from(document.querySelectorAll('.pg-stage, .pg-row, .pg-toolbar, .pg-bar'))
                .filter(node => node.scrollWidth > node.clientWidth + 1).map(node => node.className)`);
            assert.deepEqual(overflow, [], slug + ' should fit a narrow screen');
            assert.match(await evaluate("document.querySelector('.pg-status').textContent"), /コードのみ/);
            continue;
        }
        sources[slug] = { changed, full };
        await wait(idle, slug + ' edit');
        const after = await screenshot();
        const a = PNG.sync.read(before), b = PNG.sync.read(after);
        assert.ok(a.data.some((value, i) => Math.abs(value - b.data[i]) > 30), slug + ' pixels unchanged');
        await writeFile(join(output, 'drawing-' + slug + '.png'), after);
        await evaluate(`(() => {
            const node = ${canvas}, rect = node.getBoundingClientRect();
            node.dispatchEvent(new MouseEvent('click', {detail:1, clientX:rect.left + rect.width/4, clientY:rect.top + rect.height/4}));
        })()`);
        await wait(idle, slug + ' click');
        assert.notEqual(await evaluate(code), changed, slug + ' pointer input should update C#');
        assert.ok(await evaluate("document.querySelector('.pg-edited') !== null"));
        await evaluate("document.querySelector('.pg-reset').click()");
        await wait(idle, slug + ' reset');
        assert.equal(await evaluate(code), original);
        assert.ok(PNG.sync.read(await screenshot()).data.equals(a.data), slug + ' reset must restore all pixels');
        assert.equal(await evaluate('globalThis.documentationDeviceCount'), 1, slug + ' must reuse the device');
        if (slug === 'strokes') {
            await call('Emulation.setDeviceMetricsOverride', {width:320,height:800,deviceScaleFactor:1,mobile:true});
            assert.ok(await evaluate(`${canvas}.offsetWidth > 0 && ${canvas}.offsetWidth <= ${canvas}.parentElement.clientWidth`), 'Live canvas must fit the phone viewport');
            await call('Emulation.setDeviceMetricsOverride', {width:1024,height:900,deviceScaleFactor:1,mobile:false});
        }
    }
    if (codeOnly) await call('Emulation.setDeviceMetricsOverride', {width:1024,height:900,deviceScaleFactor:1,mobile:false});
    else await writeFile(join(output, 'drawing-sources.json'), JSON.stringify(sources));
    console.log('PASS: ' + cases.length + ' drawing playgrounds ' + (codeOnly ? 'without WebGPU' : 'with WebGPU, pointer input, code and reset'));
}

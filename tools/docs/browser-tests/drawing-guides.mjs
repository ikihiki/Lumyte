import assert from 'node:assert/strict';
import { writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { PNG } from 'pngjs';
import { drawingStartupTimeoutMs } from './browser-wait.mjs';

const cases = [
    ['rect', 'width', '256'],
    ['rounded-rect', 'cornerRadius', '48'],
    ['paint', 'radius', '48'],
    ['line', 'endY', '136'],
    ['strokes', 'lineWidth', '34'],
    ['curves', 'controlY', '160'],
    ['paths', 'rule', 'NonZero'],
    ['mesh', 'tipX', '96'],
    ['transform', 'degrees', '90'],
    ['clip', 'offsetX', '80'],
    ['clip-path', 'gap', '84'],
    ['gradients', 'midpoint', '0.2f'],
    ['layers', 'mode', 'Multiply'],
    ['image', 'spriteSize', '84'],
    ['mask', 'maskLevel', '32'],
    ['distance-field', 'fieldSize', '72'],
    ['content', 'iconGap', '54'],
    ['packets', 'sunY', '20'],
    ['svg', 'iconScale', '1.5f'],
    ['map', 'roadWidth', '19'],
    ['text', 'fontSize', '27'],
    ['text-fonts', 'mixedSize', '21'],
    ['text-wrap', 'wrapWidth', '132'],
    ['text-align', 'alignment', 'Right'],
    ['text-spacing', 'letterSpacing', '7'],
    ['text-bounds', 'spaces', '6'],
    ['text-style', 'accentSize', '27'],
    ['text-run', 'haloWidth', '0'],
    ['text-glyphs', 'magnify', '2.3f'],
    ['text-bidi', 'direction', 'RightToLeft'],
    ['text-features', 'ligatures', 'false'],
    ['text-color', 'gradient', 'false'],
    ['text-selection', 'caretIndex', '1'],
];

export async function verifyDrawingGuides({ origin, call, evaluate, wait, output }, codeOnly = false) {
    const base = origin + '/guides/graphics/drawing2d/';
    const code = "document.querySelector('.pg-source code').textContent";
    const canvas = "document.querySelector('.pg-stage canvas')";
    const idle = `(() => {
        const status = document.querySelector('.pg-status').textContent;
        if (status.includes('描画できません') || status.includes('コードのみ')) throw new Error(location.pathname + ': ' + status);
        return !document.querySelector('.pg-stage').hasAttribute('aria-busy') && !${canvas}.hidden;
    })()`;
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
        for (const [query, slug] of [['角丸', 'rounded-rect'], ['DrawTextRun', 'text-run'], ['縁取り', 'text-run'], ['折り返し', 'text-wrap'], ['SVG', 'svg'], ['MapSession', 'map']]) {
            const paths = await evaluate(`(() => {
                const input = document.querySelector('article input[type=search]');
                input.value = '${query}';
                input.dispatchEvent(new Event('input'));
                return Array.from(document.querySelectorAll('.drawing-grid li:not([hidden]) a'), a => a.pathname);
            })()`);
            assert.deepEqual(paths, ['/guides/graphics/drawing2d/' + slug + '/index.html'], query);
        }
        await call('Page.navigate', { url: origin + '/guides/graphics/text-browser/' });
        await wait(gallery + '.length', 'Text gallery', origin + '/guides/graphics/text-browser/');
        assert.equal(await evaluate(gallery + '.length'), cases.filter(([slug]) => slug.startsWith('text')).length);
    }

    if (codeOnly) await call('Emulation.setDeviceMetricsOverride', {width:320,height:800,deviceScaleFactor:1,mobile:true});
    const playgrounds = [...cases, ['map-view', 'mapZoom', '0.5f']];
    for (const [slug, key, token] of playgrounds) {
        const vector = ['svg', 'map', 'map-view'].includes(slug);
        const url = slug === 'map-view' ? origin + '/guides/ui/map-view/' : base + slug + '/';
        await call('Page.navigate', { url: url + '#playground' });
        await wait("document.querySelector('.playground > button, .pg-stage canvas')", slug + ' controls', url);
        await evaluate("document.querySelector('.playground > button')?.click()");
        await wait(canvas, slug + ' generated editor');
        const id = 'features/' + (slug === 'map-view' ? 'ui/' : 'graphics/drawing2d/') + slug + '.md#' + slug;
        assert.equal(await evaluate("document.querySelector('.drawing-story').dataset.drawingKey"), id, 'Preserve the runnable example ID');
        assert.equal(await evaluate("document.querySelectorAll('article .playground').length"), 1);
        assert.equal(await evaluate("document.querySelectorAll('article .example, .drawing-story > pre').length"), 0, 'No duplicate preview or static source');
        assert.ok(await evaluate(`document.getElementById('example-${slug}').contains(${canvas})`));
        const original = await evaluate(code);
        assert.doesNotMatch(original, /__LUMYTE_|DrawingExample2D/);
        if (slug === 'map') assert.match(original, /\bmap\.Record\(canvas\);/);
        else if (slug === 'map-view') assert.match(original, /\bsurface\.Record\(canvas\);/);
        else assert.match(original, /canvas\./);
        // SVG and maps still render when WebGPU is unavailable.
        const live = !codeOnly || vector;
        if (live) {
            // Unlike a plain start button, a poster forwards the first click into
            // the drawing (e.g. the rectangle shrinks to its center). Let the cold
            // start finish before restoring the baseline for the pixel comparison.
            const poster = await evaluate("!!document.querySelector('.pg-start img')");
            await evaluate("document.querySelector('.pg-start').click()");
            await wait(idle, slug + ' start', '', { timeoutMs: drawingStartupTimeoutMs });
            if (poster) {
                await evaluate("document.querySelector('.pg-reset').click()");
                await wait(idle, slug + ' initial reset');
            }
            assert.equal(await evaluate(code), original, slug + ' initial values');
        }
        const before = live ? await screenshot() : null;
        await evaluate(`(() => {
            const field = document.getElementById('pg-${key}');
            const edit = value => {
                if (field.type === 'checkbox') field.checked = value === 'true';
                else field.value = value;
                field.dispatchEvent(new Event(field.type === 'range' ? 'input' : 'change'));
            };
            if (field.type === 'range') edit(field.min);
            edit('${token.replace(/f$/, '')}');
        })()`);
        const changed = await evaluate(code);
        assert.notEqual(original, changed, slug);
        assert.ok(await evaluate("document.querySelector('.pg-edited') !== null"), slug + ' edited row');
        assert.ok(changed.includes(key + ' = ') && changed.includes(token + ';'), slug + ' edited source: ' + changed);
        await evaluate("document.querySelector('.pg-toolbar button:nth-of-type(2)').click()");
        const full = await evaluate(code);
        assert.match(full, /return new DrawingExample2D/);
        assert.ok(full.includes(token + ';') && !full.includes('__LUMYTE_'), slug);
        await evaluate("document.querySelector('.pg-toolbar button').click()");
        if (!live) {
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
        assert.equal(await evaluate(code), changed, slug + ' C# values should round-trip');
        if (vector) {
            assert.ok(await evaluate(`${canvas}.offsetWidth > 0 && ${canvas}.offsetWidth <= ${canvas}.parentElement.clientWidth`), slug + ' live canvas must fit');
        }
        const after = await screenshot();
        const a = PNG.sync.read(before), b = PNG.sync.read(after);
        assert.ok(a.data.some((value, i) => Math.abs(value - b.data[i]) > 30), slug + ' pixels unchanged');
        await writeFile(join(output, 'drawing-' + slug + '.png'), after);
        if (slug === 'map-view') {
            const point = await evaluate(`(() => {
                const r = ${canvas}.getBoundingClientRect();
                return {x:r.left + r.width / 2, y:r.top + r.height / 2};
            })()`);
            await call('Input.dispatchMouseEvent', {type:'mousePressed', ...point, button:'left', buttons:1, clickCount:1});
            await call('Input.dispatchMouseEvent', {type:'mouseMoved', x:point.x + 30, y:point.y, button:'left', buttons:1});
            await call('Input.dispatchMouseEvent', {type:'mouseReleased', x:point.x + 30, y:point.y, button:'left', buttons:0});
            await wait("Number(document.querySelector('#pg-longitude').value) < 0", 'MapView drag');
            await call('Input.dispatchMouseEvent', {type:'mouseWheel', ...point, deltaX:0, deltaY:-80});
            await wait("Number(document.querySelector('#pg-mapZoom').value) > 0.5", 'MapView wheel');
            await wait(idle, 'MapView after zoom');
            const zoomed = PNG.sync.read(await screenshot());
            assert.ok(!zoomed.data.equals(b.data), 'MapView zoom must change the image');
            const colors = new Set();
            for (let pixel = 0; pixel < zoomed.data.length; pixel += 4) colors.add(zoomed.data.readUInt32BE(pixel));
            assert.ok(colors.size > 3, 'MapView must not go blank after zoom');
        } else {
            await evaluate(`(() => {
                const node = ${canvas}, rect = node.getBoundingClientRect();
                node.dispatchEvent(new MouseEvent('click', {detail:1, clientX:rect.left + rect.width/4, clientY:rect.top + rect.height/4}));
            })()`);
        }
        await wait(idle, slug + ' click');
        assert.notEqual(await evaluate(code), changed, slug + ' pointer input should update C#');
        if (slug === 'paint') {
            // The standalone circle used to be tested on a second, identical launch card.
            assert.ok((await evaluate(code)).includes('warm = true;'), 'A click switches to orange');
        }
        await evaluate("document.querySelector('.pg-reset').click()");
        await wait(idle, slug + ' reset');
        assert.equal(await evaluate(code), original);
        const reset = await screenshot();
        const restored = PNG.sync.read(reset);
        if (!restored.data.equals(a.data)) {
            await writeFile(join(output, 'drawing-' + slug + '-before.png'), before);
            await writeFile(join(output, 'drawing-' + slug + '-reset.png'), reset);
        }
        assert.ok(restored.data.equals(a.data), slug + ' reset must restore all pixels');
        console.log('Verified drawing: ' + slug);
        assert.equal(await evaluate('globalThis.documentationDeviceCount || 0'), vector ? 0 : 1, slug + ' GPU device count');
        if (slug === 'strokes') {
            await call('Emulation.setDeviceMetricsOverride', {width:320,height:800,deviceScaleFactor:1,mobile:true});
            assert.ok(await evaluate(`${canvas}.offsetWidth > 0 && ${canvas}.offsetWidth <= ${canvas}.parentElement.clientWidth`), 'Live canvas must fit the phone viewport');
            await call('Emulation.setDeviceMetricsOverride', {width:1024,height:900,deviceScaleFactor:1,mobile:false});
        }
    }
    if (codeOnly) await call('Emulation.setDeviceMetricsOverride', {width:1024,height:900,deviceScaleFactor:1,mobile:false});
    else await writeFile(join(output, 'drawing-sources.json'), JSON.stringify(sources));
    console.log('PASS: ' + playgrounds.length + ' drawing playgrounds ' + (codeOnly ? 'without WebGPU' : 'with WebGPU, pointer input, code and reset'));
}

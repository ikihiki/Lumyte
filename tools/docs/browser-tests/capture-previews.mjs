import assert from 'node:assert/strict';
import { glob, readFile, writeFile } from 'node:fs/promises';
import { dirname, join } from 'node:path';
import { PNG } from 'pngjs';

// Capture the published Wasm, not a second implementation of the examples.
// Use the compositor for screenshots; the runtime needs no texture readback.
export async function capturePreviews({ root, call, evaluate, reuse = false }) {
    await call('Emulation.setDeviceMetricsOverride', { width: 800, height: 600, deviceScaleFactor: 1, mobile: false });
    await evaluate(`(async () => {
        window.posterRuntime = await window.lumytePreviewRuntime();
        window.captureExample = async (key, vector) => {
            const canvas = document.createElement('canvas');
            canvas.width = 320;
            canvas.height = 180;
            canvas.style.cssText = 'position: fixed; top: 0; left: 0; z-index: 2147483647';
            document.body.replaceChildren(canvas);
            const session = await window.posterRuntime.drawing(key, canvas.getContext(vector ? '2d' : 'webgpu'));
            // Open the new session first so all captures reuse the same device.
            await window.previousPreview?.stop();
            window.previousPreview = session;
            if (vector) await session.play('', -1, -1, canvas.width, canvas.height);
            else await session.input('frame', 0, 0, canvas.width, canvas.height);
            await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
        };
    })()`);
    async function capture(key, vector = false) {
        await evaluate(`window.captureExample(${JSON.stringify(key)}, ${vector})`);
        const image = await call('Page.captureScreenshot', {
            format: 'png', fromSurface: true, clip: { x: 0, y: 0, width: 320, height: 180, scale: 1 },
        });
        return 'data:image/png;base64,' + image.data;
    }
    function validatePoster(value, key) {
        assert.match(value ?? '', /^data:image\/png;base64,iVBORw0KGgo/u, 'Missing PNG for ' + key);
        const png = PNG.sync.read(Buffer.from(value.split(',')[1], 'base64'));
        assert.deepEqual([png.width, png.height], [320, 180], key);
    }
    async function saveOrCheck(file, slug, story) {
        if (!reuse) {
            story.Poster = await capture('playground:' + slug, story.Vector);
            validatePoster(story.Poster, file);
            await writeFile(join(root, file), JSON.stringify(story));
            return;
        }
        const { Poster, ...saved } = JSON.parse(await readFile(join(root, file), 'utf8'));
        validatePoster(Poster, file);
        assert.deepEqual(saved, story, 'Controls do not match the published runtime: ' + file);
    }
    const verb = reuse ? 'Verified ' : 'Captured ';
    let controls = 0;
    for await (const file of glob('guides/ui/components/*/index.html', { cwd: root })) {
        const slug = dirname(file).split(/[\\/]/).pop();
        const html = await readFile(join(root, file), 'utf8');
        assert.ok(html.includes('<h2 id="playground">'), 'Missing Playground in ' + file);
        const story = await evaluate(`window.posterRuntime.controls(${JSON.stringify(slug)})`);
        assert.ok(story.Fields.some(field => field.Name === 'isEnabled'), 'Missing widget controls for ' + file);
        assert.equal(new Set(story.Fields.map(field => field.Name)).size, story.Fields.length, 'Repeated control in ' + file);
        assert.equal(story.Component.split(/[<(]/)[0], story.Name, 'Missing component expression in ' + file);
        assert.ok(story.Component.includes('(__LUMYTE_ARGS__)'), 'Missing arguments in ' + file);
        for (const field of story.Fields.filter(field => ['enum','choice'].includes(field.Kind))) {
            assert.ok(field.Choices.includes(field.Initial) || (field.Nullable && field.Initial === null), field.Name + ' in ' + file);
        }
        await saveOrCheck(join(dirname(file), 'controls.json'), slug, story);
        controls++;
    }
    assert.ok(controls > 0, 'No component pages found');
    console.log(verb + controls + ' playgrounds');
    let drawings = 0;
    for await (const file of glob(['guides/graphics/drawing2d/*/controls.json', 'guides/ui/map-view/controls.json'], { cwd: root })) {
        const slug = 'drawing2d/' + dirname(file).split(/[\\/]/).pop();
        const story = await evaluate(`window.posterRuntime.controls(${JSON.stringify(slug)})`);
        assert.ok(story.Fields.length && story.Fields.every(field => field.Owner === 'Drawing'), file);
        for (const field of story.Fields) {
            assert.ok(story.Component.includes('__LUMYTE_' + field.Name + '__'), field.Name);
            if (field.Kind === 'enum') assert.ok(field.Choices.includes(field.Initial), field.Name);
        }
        await saveOrCheck(file, slug, story);
        drawings++;
    }
    console.log(verb + drawings + ' drawing playgrounds');
    let count = 0;
    for await (const file of glob('guides/**/previews.json', { cwd: root })) {
        const html = await readFile(join(root, dirname(file), 'index.html'), 'utf8');
        const posters = Object.create(null);
        const saved = reuse ? JSON.parse(await readFile(join(root, file), 'utf8')) : null;
        for (const [, src] of html.matchAll(/data-example-src="([^"]+)"/gu)) {
            const url = new URL(src.replaceAll('&amp;', '&'), 'https://localhost');
            if (url.searchParams.get('kind') !== 'drawing2d') continue;
            const key = url.searchParams.get('example');
            assert.ok(key && !(key in posters), 'Missing or repeated example in ' + file);
            posters[key] = reuse ? saved[key] : await capture(key);
            validatePoster(posters[key], key);
            count++;
        }
        assert.ok(Object.keys(posters).length, 'Missing drawing examples in ' + file);
        if (reuse) assert.deepEqual(Object.keys(saved).sort(), Object.keys(posters).sort(), file);
        else await writeFile(join(root, file), JSON.stringify(posters));
    }
    await evaluate('window.previousPreview?.stop()');
    await call('Emulation.clearDeviceMetricsOverride');
    assert.ok(count > 0, 'No preview images captured');
    console.log(verb + count + ' initial WebGPU frames');
}

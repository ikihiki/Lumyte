import assert from 'node:assert/strict';
import { glob, readFile, writeFile } from 'node:fs/promises';
import { dirname, join } from 'node:path';

// Capture the published Wasm, not a second implementation of the examples.
// Use the compositor for screenshots; the runtime needs no texture readback.
export async function capturePreviews({ root, call, evaluate }) {
    await call('Emulation.setDeviceMetricsOverride', { width: 800, height: 600, deviceScaleFactor: 1, mobile: false });
    await evaluate(`(async () => {
        window.posterRuntime = await window.lumytePreviewRuntime();
        window.captureExample = async key => {
            const canvas = document.createElement('canvas');
            canvas.width = 320;
            canvas.height = 180;
            canvas.style.cssText = 'position: fixed; top: 0; left: 0; z-index: 2147483647';
            document.body.replaceChildren(canvas);
            const session = await window.posterRuntime.drawing(key, canvas.getContext('webgpu'));
            // Open the new session first so all captures reuse the same device.
            await window.previousPreview?.stop();
            window.previousPreview = session;
            await session.input('frame', 0, 0, canvas.width, canvas.height);
            await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
        };
    })()`);
    async function capture(key) {
        await evaluate(`window.captureExample(${JSON.stringify(key)})`);
        const image = await call('Page.captureScreenshot', {
            format: 'png', fromSurface: true, clip: { x: 0, y: 0, width: 320, height: 180, scale: 1 },
        });
        return 'data:image/png;base64,' + image.data;
    }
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
        story.Poster = await capture('playground:' + slug);
        await writeFile(join(root, dirname(file), 'controls.json'), JSON.stringify(story));
        controls++;
    }
    assert.ok(controls > 0, 'No component pages found');
    console.log('Captured ' + controls + ' playgrounds');
    let drawings = 0;
    for await (const file of glob('guides/graphics/drawing2d/*/controls.json', { cwd: root })) {
        const slug = 'drawing2d/' + dirname(file).split(/[\\/]/).pop();
        const story = await evaluate(`window.posterRuntime.controls(${JSON.stringify(slug)})`);
        assert.ok(story.Fields.length && story.Fields.every(field => field.Owner === 'Drawing'), file);
        for (const field of story.Fields) {
            assert.ok(story.Component.includes('__LUMYTE_' + field.Name + '__'), field.Name);
            if (field.Kind === 'enum') assert.ok(field.Choices.includes(field.Initial), field.Name);
        }
        story.Poster = await capture('playground:' + slug);
        await writeFile(join(root, file), JSON.stringify(story));
        drawings++;
    }
    console.log('Captured ' + drawings + ' drawing playgrounds');
    let count = 0;
    for await (const file of glob('guides/**/previews.json', { cwd: root })) {
        const html = await readFile(join(root, dirname(file), 'index.html'), 'utf8');
        const posters = Object.create(null);
        for (const [, src] of html.matchAll(/data-example-src="([^"]+)"/gu)) {
            const url = new URL(src.replaceAll('&amp;', '&'), 'https://localhost');
            if (url.searchParams.get('kind') !== 'drawing2d') continue;
            const key = url.searchParams.get('example');
            assert.ok(key && !(key in posters), 'Missing or repeated example in ' + file);
            posters[key] = await capture(key);
            count++;
        }
        assert.ok(Object.keys(posters).length, 'Missing drawing examples in ' + file);
        await writeFile(join(root, file), JSON.stringify(posters));
    }
    await evaluate('window.previousPreview?.stop()');
    await call('Emulation.clearDeviceMetricsOverride');
    assert.ok(count > 0, 'No preview images captured');
    console.log('Captured ' + count + ' initial WebGPU frames');
}

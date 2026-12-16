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
    let count = 0;
    for await (const file of glob('guides/**/previews.json', { cwd: root })) {
        const html = await readFile(join(root, dirname(file), 'index.html'), 'utf8');
        if (html.includes('<h2 id="playground">')) {
            const slug = dirname(file).split(/[\\/]/).pop();
            const story = await evaluate(`window.posterRuntime.controls(${JSON.stringify(slug)})`);
            assert.ok(story.Fields.some(field => field.Name === 'isEnabled'), 'Missing widget controls for ' + file);
            assert.equal(new Set(story.Fields.map(field => field.Name)).size, story.Fields.length, 'Repeated control in ' + file);
            assert.ok(story.Component.startsWith(story.Name + '(__LUMYTE_ARGS__)'), 'Missing component expression in ' + file);
            for (const field of story.Fields.filter(field => field.Kind === 'enum')) {
                assert.ok(field.Choices.includes(field.Initial) || (field.Nullable && field.Initial === null), field.Name + ' in ' + file);
            }
            await writeFile(join(root, dirname(file), 'controls.json'), JSON.stringify(story));
        }
        const posters = Object.create(null);
        for (const [, src] of html.matchAll(/data-example-src="([^"]+)"/gu)) {
            const url = new URL(src.replaceAll('&amp;', '&'), 'https://localhost');
            if (url.searchParams.get('kind') !== 'drawing2d') continue;
            const key = url.searchParams.get('example');
            assert.ok(key && !(key in posters), 'Missing or repeated example in ' + file);
            await evaluate(`window.captureExample(${JSON.stringify(key)})`);
            const image = await call('Page.captureScreenshot', {
                format: 'png', fromSurface: true, clip: { x: 0, y: 0, width: 320, height: 180, scale: 1 },
            });
            posters[key] = 'data:image/png;base64,' + image.data;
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

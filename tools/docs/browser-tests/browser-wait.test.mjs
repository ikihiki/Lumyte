import assert from 'node:assert/strict';
import test from 'node:test';
import { readFile } from 'node:fs/promises';
import { createBrowserWait, drawingStartupTimeoutMs, interactionTimeoutMs } from './browser-wait.mjs';

function fixture(readyAt, url = 'https://example.test/drawing/') {
    let elapsed = 0, evaluations = 0;
    const wait = createBrowserWait({
        evaluate: async () => { evaluations++; return elapsed >= readyAt; },
        currentUrl: () => url,
        errors: () => ['GPU diagnostic'],
        now: () => elapsed,
        pause: async duration => { elapsed += duration; },
    });
    return { wait, elapsed: () => elapsed, evaluations: () => evaluations };
}

test('cold first-frame GPU work may finish after the interaction deadline', async () => {
    const page = fixture(150000);
    await page.wait('ready', 'layers start', '', { timeoutMs: drawingStartupTimeoutMs });
    assert.equal(page.elapsed(), 150000);
});

test('editing and reset keep the original two-minute deadline', async () => {
    const page = fixture(150000);
    await assert.rejects(page.wait('ready', 'layers edit'), /Timed out: layers edit after 120000ms/);
    assert.equal(page.elapsed(), interactionTimeoutMs);
});

test('a stuck startup still fails with its URL and browser diagnostics', async () => {
    const page = fixture(Infinity);
    await assert.rejects(page.wait('ready', 'layers start', '', { timeoutMs: drawingStartupTimeoutMs }),
        /Timed out: layers start after 300000ms; url: https:\/\/example.test\/drawing\/; errors: GPU diagnostic/);
    assert.equal(page.elapsed(), drawingStartupTimeoutMs);
});

test('navigation cannot satisfy a wait from the previous document', async () => {
    const page = fixture(0);
    await assert.rejects(page.wait('ready', 'redirect', 'https://example.test/other/'), /Timed out: redirect/);
    assert.equal(page.evaluations(), 0);
});

test('browser exceptions fail immediately rather than consuming the startup budget', async () => {
    const wait = createBrowserWait({ evaluate: async () => { throw new Error('WebGPU validation'); },
        currentUrl: () => '', errors: () => [], pause: async () => assert.fail('No retry after a browser exception') });
    await assert.rejects(wait('ready', 'layers start', '', { timeoutMs: drawingStartupTimeoutMs }), /WebGPU validation/);
});

test('drawing guides pass the cold-start budget only to the first frame', async () => {
    const source = await readFile(new URL('./drawing-guides.mjs', import.meta.url), 'utf8');
    assert.ok(source.includes("await wait(idle, slug + ' start', '', { timeoutMs: drawingStartupTimeoutMs });"));
    assert.equal((source.match(/timeoutMs: drawingStartupTimeoutMs/g) || []).length, 1);
    assert.ok(source.includes("await wait(idle, slug + ' initial reset');"));
});

test('standalone transport exists before the first responsive frame', async () => {
    const source = await readFile(new URL('../../../samples/Lumyte.Documentation.Runner/wwwroot/drawing2d/preview.js', import.meta.url), 'utf8');
    const transport = source.indexOf("if (responsive) transport = createTransport('Focus 3 min / full range');");
    const frame = source.indexOf("host.documentationReady = input('frame');");
    assert.ok(transport >= 0 && frame > transport);
});

import assert from 'node:assert/strict';
import { mkdtemp, mkdir, writeFile, readFile, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { verifyGuideLinks } from './guide-links.mjs';

async function fixture(t, linked) {
    const root = await mkdtemp(join(tmpdir(), 'lumyte-guide-links-'));
    t.after(() => rm(root, { recursive: true, force: true }));
    const guide = 'guides/ui/charts/virtual-data/index.html';
    const link = linked ? '<a href="../guides/ui/charts/virtual-data/index.html#example-virtual-line">Virtual data</a>' : '';
    const pages = {
        'samples/index.html': '<h1>Samples</h1>' + link,
        [guide]: '<div id="example-virtual-line" data-example-src="/interactive/index.html?example=virtual-line"></div>',
        'guides/graphics/index.html': '<a href="drawing2d/svg/index.html">SVG</a><a href="drawing2d/map/index.html">Map</a>',
        'guides/graphics/drawing2d/svg/index.html': 'SVG',
        'guides/graphics/drawing2d/map/index.html': '<a href="/guides/maps/browser/">Tiles</a>',
        'guides/ui/index.html': '<a href="map-view/index.html">MapView</a>',
        'guides/ui/map-view/index.html': '<a href="/guides/maps/browser/">Tiles</a>',
        'guides/maps/browser/index.html': '<a href="/interactive/maps/browser/index.html">WebGPU</a>',
    };
    for (const [path, content] of Object.entries(pages)) {
        await mkdir(join(root, path, '..'), { recursive: true });
        await writeFile(join(root, path), '<article>' + content + '</article>');
    }
    await mkdir(join(root, 'interactive/maps/browser'), { recursive: true });
    await writeFile(join(root, 'interactive/maps/browser/index.html'), 'WebGPU');
    await writeFile(join(root, 'index.json'), JSON.stringify(pages));
    return root;
}

test('a runnable guide missing from the sample index fails before browser launch', async t => {
    await assert.rejects(verifyGuideLinks(await fixture(t, false)), /Missing from samples: guides\/ui\/charts\/virtual-data\/index\.html/u);
});

test('a runnable guide linked from the sample index passes the published-link contract', async t => {
    await verifyGuideLinks(await fixture(t, true));
});

test('both chart virtualization examples remain discoverable from the real sample index', async () => {
    const samples = await readFile('docs/samples.md', 'utf8');
    for (const name of ['virtual-line', 'virtual-chart-list']) {
        assert.ok(samples.includes('(features/ui/charts/virtual-data.md#example-' + name + ')'), 'Missing chart sample link: ' + name);
    }
});

test('the observatory executable remains discoverable in the sample index', async () => {
    const samples = await readFile('docs/samples.md', 'utf8');
    assert.ok(samples.includes('(features/ui/charts/observatory.md#example-shop-observatory)'));
});

test('the fixture still enforces both map learning paths', async t => {
    const root = await fixture(t, true);
    await writeFile(join(root, 'guides/graphics/index.html'), '<article><a href="drawing2d/map/index.html">Map</a></article>');
    await assert.rejects(verifyGuideLinks(root), /Missing guide link: graphics → drawing2d\/svg\/index\.html/u);
});

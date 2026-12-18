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
    const pages = {
        'samples/index.html': '<article><h1>Samples</h1>' + (linked ? '<a href="../guides/ui/charts/virtual-data/index.html#example-virtual-line">Virtual data</a>' : '') + '</article>',
        [guide]: '<article><div id="example-virtual-line" data-example-src="/interactive/index.html?example=virtual-line"></div></article>',
        'guides/graphics/index.html': '<article><a href="drawing2d/svg/index.html">SVG</a><a href="drawing2d/map/index.html">Map</a></article>',
        'guides/graphics/drawing2d/svg/index.html': '<article>SVG</article>',
        'guides/graphics/drawing2d/map/index.html': '<article><a href="/interactive/maps/browser/index.html">Map</a></article>',
        'guides/ui/index.html': '<article><a href="map-view/index.html">MapView</a></article>',
        'guides/ui/map-view/index.html': '<article><a href="/interactive/maps/browser/index.html">MapView</a></article>',
    };
    await mkdir(join(root, 'interactive/maps/browser'), { recursive: true });
    await writeFile(join(root, 'interactive/maps/browser/index.html'), '<main>Map application</main>');
    for (const [file, html] of Object.entries(pages)) {
        await mkdir(join(root, file, '..'), { recursive: true });
        await writeFile(join(root, file), html);
    }
    await writeFile(join(root, 'index.json'), JSON.stringify(Object.fromEntries(Object.keys(pages).map(file => [file, {}]))));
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

test('the fixture still enforces both map learning paths', async t => {
    const root = await fixture(t, true);
    await writeFile(join(root, 'guides/graphics/index.html'), '<article><a href="drawing2d/map/index.html">Map</a></article>');
    await assert.rejects(verifyGuideLinks(root), /Missing guide link: graphics → drawing2d\/svg\/index\.html/u);
});

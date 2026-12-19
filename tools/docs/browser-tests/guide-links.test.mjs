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

test('the fixture still enforces both map learning paths', async t => {
    const root = await fixture(t, true);
    await writeFile(join(root, 'guides/graphics/index.html'), '<article><a href="drawing2d/map/index.html">Map</a></article>');
    await assert.rejects(verifyGuideLinks(root), /Missing guide link: graphics → drawing2d\/svg\/index\.html/u);
});

async function componentFixture(t, slug, count, linked = true) {
    const root = await fixture(t, true);
    const path = 'guides/ui/components/' + slug + '/index.html';
    const content = '<h2>テーマ・スタイルのリファレンス</h2>'
        + '<section class="component-story" id="example-try-image"></section>'.repeat(count);
    await mkdir(join(root, path, '..'), { recursive: true });
    await writeFile(join(root, path), '<article>' + content + '</article>');
    const index = JSON.parse(await readFile(join(root, 'index.json'), 'utf8'));
    index[path] = content;
    await writeFile(join(root, 'index.json'), JSON.stringify(index));
    if (linked) {
        const samples = join(root, 'samples/index.html');
        await writeFile(samples, (await readFile(samples, 'utf8')).replace('</article>', '<a href="../' + path + '">Component</a></article>'));
    }
    return root;
}

test('an Image can have a Markdown Playground and a separate host-backed gallery story', async t => {
    await verifyGuideLinks(await componentFixture(t, 'image', 1));
});

test('host-backed components without a Markdown Playground still have no component-story', async t => {
    await verifyGuideLinks(await componentFixture(t, 'text-box', 0));
});

test('the Image Markdown Playground cannot be omitted or duplicated', async t => {
    for (const count of [0, 2]) {
        await assert.rejects(verifyGuideLinks(await componentFixture(t, 'image', count)), /guides\/ui\/components\/image\/index\.html/u);
    }
});

test('a host-backed component with a Markdown Playground must still be in the sample index', async t => {
    await assert.rejects(verifyGuideLinks(await componentFixture(t, 'image', 1, false)), /Missing from samples: guides\/ui\/components\/image\/index\.html/u);
});

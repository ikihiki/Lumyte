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
    await mkdir(join(root, 'samples'), { recursive: true });
    await mkdir(join(root, 'guides/ui/charts/virtual-data'), { recursive: true });
    await writeFile(join(root, 'index.json'), JSON.stringify({ 'samples/index.html': {}, [guide]: {} }));
    const link = linked ? '<a href="../guides/ui/charts/virtual-data/index.html#example-virtual-line">Virtual data</a>' : '';
    await writeFile(join(root, 'samples/index.html'), '<article><h1>Samples</h1>' + link + '</article>');
    await writeFile(join(root, guide), '<article><div id="example-virtual-line" data-example-src="/interactive/index.html?example=virtual-line"></div></article>');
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

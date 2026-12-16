import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import test from 'node:test';
import vm from 'node:vm';

const source = await readFile(new URL('../../../samples/Lumyte.Documentation.Runner/wwwroot/host.js', import.meta.url), 'utf8');
for (const [key, expected, kind] of [
    ['features/signals/README.md#counter', 'signals'],
    ['features/graphics/drawing2d/shapes.md#rectangle', 'drawing2d'],
    ...['first-line', 'gaps-and-order', 'shared-dashboard'].map(id => ['features/ui/charts/line-chart.md#' + id, 'drawing2d']),
    ['features/ui/layout.md#columns', 'drawing2d', 'drawing2d'],
    ['features/animation/README.md#fade', 'signals', 'signals'],
    ['features/ui/headless.md#hit-test', 'signals', 'signals'],
    ['features/ui/layout.md#columns', null, '../other'],
    ['features/unknown/example.md#missing', null],
]) {
    test('unified browser host routing: ' + key + (kind ? ' (' + kind + ')' : ''), async () => {
        const elements = new Map(['#status', '#signals', '#drawing'].map(id => [id, { dataset: {}, hidden: true, remove() { this.removed = true; } }]));
        const links = [], imports = [];
        const context = vm.createContext({ URL, URLSearchParams,
            location: { search: '?example=' + encodeURIComponent(key) + (kind ? '&kind=' + encodeURIComponent(kind) : '') }, console,
            document: { querySelector: id => elements.get(id), createElement: () => ({}), head: { append: link => links.push(link) } },
        });
        context.loadHost = async specifier => { imports.push(specifier); };
        // Keep routing and DOM operations intact; intercept only the module load.
        vm.runInContext(source.replaceAll('import.meta.url', JSON.stringify('https://example.test/examples/host.js')).replace('import(`', 'loadHost(`'), context);
        if (expected === null) {
            assert.equal(elements.get('#status').dataset.result, 'failed');
            assert.deepEqual(imports, []); assert.deepEqual(links, []);
        } else {
            assert.deepEqual(imports, [`./${expected}/host.js`]);
            assert.equal(links[0].href, `https://example.test/examples/${expected}/host.css`);
            assert.equal(elements.get(expected === 'signals' ? '#signals' : '#drawing').hidden, false);
            assert.equal(elements.get(expected === 'signals' ? '#drawing' : '#signals').removed, true);
        }
    });
}

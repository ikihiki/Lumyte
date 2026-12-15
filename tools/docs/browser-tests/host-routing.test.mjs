import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import test from 'node:test';
import vm from 'node:vm';

const source = await readFile(new URL('../../../samples/Lumyte.Documentation.Runner/wwwroot/host.js', import.meta.url), 'utf8');
for (const [key, expected] of [
    ['features/signals/README.md#counter', 'signals'],
    ['features/graphics/drawing2d/shapes.md#rectangle', 'drawing2d'],
    ...['first-line', 'gaps-and-order', 'shared-dashboard'].map(id => ['features/ui/charts/line-chart.md#' + id, 'drawing2d']),
    ['features/unknown/example.md#missing', null],
]) {
    test('unified browser host routing: ' + key, async () => {
        const elements = new Map(['#status', '#signals', '#drawing'].map(id => [id, { dataset: {}, hidden: true, remove() { this.removed = true; } }]));
        const links = [], imports = [];
        const context = vm.createContext({ URL, URLSearchParams,
            location: { search: '?example=' + encodeURIComponent(key) }, console,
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

test('C# entry point initializes the drawing host for every chart route', async () => {
    const dispatch = await readFile(new URL('../../../samples/Lumyte.Documentation.Runner/Host/Browser/BrowserSampleHost.cs', import.meta.url), 'utf8');
    const branch = dispatch.match(/if \(([^{}]+)\)\s*\{\s*await Lumyte\.Documentation\.Drawing2D\.Browser\.Program\.StartAsync\(\);\s*return;/);
    assert.ok(branch, 'Drawing previews must initialize the interactive GPU host before returning');
    for (const prefix of ['features/graphics/drawing2d/', 'features/ui/charts/']) {
        assert.ok(branch[1].includes(`key.StartsWith("${prefix}", StringComparison.Ordinal)`), prefix);
    }
});

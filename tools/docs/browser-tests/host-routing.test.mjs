import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import test from 'node:test';
import vm from 'node:vm';
import { replacementFor } from '../../../samples/Lumyte.Documentation.Runner/wwwroot/replaced-examples.js';

const source = await readFile(new URL('../../../samples/Lumyte.Documentation.Runner/wwwroot/host.js', import.meta.url), 'utf8');
for (const [key, expected, kind] of [
    ...['button', 'switch', 'check-box', 'slider'].flatMap(slug => [
        ['features/ui/components/' + slug + '.md#look-basic', '/guides/ui/components/' + slug + '/#playground', 'drawing2d'],
        ['features/ui/components/' + slug + '.md#look-color', 'drawing2d', 'drawing2d'],
    ]),
    ...['look-vertical', 'steps'].map(id => ['features/ui/components/slider.md#' + id, '/guides/ui/components/slider/#playground', 'drawing2d']),
    ...['navigation', 'launch'].map(page => ['features/ui/tutorial/' + page + '.md#settings-' + page, '/guides/ui/tutorial/#example-settings-tour', 'drawing2d']),
    ['features/ui/tutorial.md#settings-tour', 'drawing2d', 'drawing2d'],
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
        const links = [], imports = [], redirects = [];
        const context = vm.createContext({ URL, URLSearchParams, replacementFor,
            location: { pathname: '/interactive/index.html', replace: url => redirects.push(url),
                search: '?example=' + encodeURIComponent(key) + (kind ? '&kind=' + encodeURIComponent(kind) : '') }, console,
            document: { querySelector: id => elements.get(id), createElement: () => ({}), head: { append: link => links.push(link) } },
        });
        context.loadHost = async specifier => { imports.push(specifier); };
        // Inject the real static import into the script context and intercept the runtime load.
        const script = source.replace("import { replacementFor } from './replaced-examples.js';", '');
        vm.runInContext(script.replaceAll('import.meta.url', JSON.stringify('https://example.test/examples/host.js')).replace('import(`', 'loadHost(`'), context);
        if (expected?.startsWith('/')) {
            assert.deepEqual(redirects, [expected]);
            assert.deepEqual(imports, []); assert.deepEqual(links, []);
            return;
        }
        assert.deepEqual(redirects, []);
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

test('first swatch activation updates position and clicks before a single rendering response', async () => {
    const preview = await readFile(new URL('../../../samples/Lumyte.Documentation.Runner/wwwroot/drawing2d/preview.js', import.meta.url), 'utf8');
    const activation = preview.split('host.activateSwatch = async (x, y) => {')[1]?.split('};')[0];
    assert.ok(activation);
    assert.equal((activation.match(/await input\(/gu) || []).length, 1);
    assert.ok(activation.includes("input('activate', x, y)"));
    const managed = await readFile(new URL('../../../samples/Lumyte.Documentation.Runner/Host/Browser/Drawing2D/Program.cs', import.meta.url), 'utf8');
    const action = managed.split('case "activate":')[1]?.split('break;')[0];
    assert.ok(action);
    assert.ok(action.indexOf('_example.MovePointer(') >= 0);
    assert.ok(action.indexOf('_example.Click()') > action.indexOf('_example.MovePointer('));
});

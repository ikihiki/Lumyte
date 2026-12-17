import assert from 'node:assert/strict';
import { readFile, readdir } from 'node:fs/promises';
import test from 'node:test';

const root = new URL('../../../', import.meta.url);
const cases = [
    ['audio/browser', 'Lumyte.Audio.Browser.Sample.Program'],
    ['audio/execution-browser', 'Lumyte.Audio.Execution.Browser.Sample.Program'],
    ['graphics/browser', 'Lumyte.Graphics.Browser.Sample.Program'],
    ['graphics/text-browser', 'Lumyte.Graphics.Text.Parley.Browser.Sample.Program'],
    ['maps/browser', 'Lumyte.Maps.Browser.Sample.BrowserProbe'],
    ['ui/application-browser', 'Lumyte.UI.Application.Browser.Sample.BrowserProbe'],
    ['ui/browser', 'Lumyte.UI.Browser.Sample.Program'],
    ['ui/navigation-browser', 'Lumyte.UI.Navigation.Browser.Sample.BrowserProbe'],
    ['ui/pages-browser', 'Lumyte.UI.Navigation.Browser.Sample.BrowserProbe'],
    ['ui/transitions-browser', 'Lumyte.UI.Transitions.Browser.Sample.BrowserProbe'],
];
for (const [page, managedType] of cases) {
    test(`${page} keeps its managed export namespace in the shared assembly`, async () => {
        const source = await readFile(new URL(`samples/Lumyte.Documentation.Runner/wwwroot/${page}/main.js`, root), 'utf8');
        assert.ok(source.includes(`exports.${managedType}`));
        assert.ok(source.includes('runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName)'));
        assert.ok(!source.includes('exports.Lumyte.Documentation.Runner.'));
        assert.ok(source.includes('../../_framework/dotnet.js'));
    });
}

// SiteBuilder and ControlsGenerator both use this heading to expose a component playground.
test('every published component keeps its Playground generation marker', async () => {
    const directory = new URL('docs/features/ui/components/', root);
    const files = (await readdir(directory)).filter(file => file.endsWith('.md'));
    assert.ok(files.length > 0);
    for (const file of files) {
        const source = await readFile(new URL(file, directory), 'utf8');
        assert.match(source, /^## Playground\r?$/mu, `Missing Playground in ${file}`);
    }
});

test('chart components are grouped and linked from all reference entry points', async () => {
    const navigation = await readFile(new URL('tools/docs/Lumyte.Documentation.Site/SiteNavigation.cs', root), 'utf8');
    const section = navigation.split('("部品：チャート", [')[1]?.split(']),')[0];
    assert.ok(section, 'Missing chart component section');
    const catalog = await readFile(new URL('docs/features/ui/components.md', root), 'utf8');
    const api = await readFile(new URL('docs/features/ui/api.md', root), 'utf8');
    for (const slug of ['line-chart', 'scatter-chart', 'chart-scale', 'line-plot', 'scatter-plot', 'chart-legend']) {
        assert.ok(section.includes(`components/${slug}`), slug);
        assert.ok(catalog.includes(`components/${slug}.md`), slug);
        assert.ok(api.includes(`components/${slug}.md`), slug);
    }
});

test('chart playgrounds follow the examples and precede properties like other components', async () => {
    for (const slug of ['line-chart', 'scatter-chart', 'chart-scale', 'line-plot', 'scatter-plot', 'chart-legend']) {
        const source = await readFile(new URL(`docs/features/ui/components/${slug}.md`, root), 'utf8');
        const headings = [...source.matchAll(/^## (.+)$/gmu)].map(match => match[1]);
        const index = headings.indexOf('Playground');
        assert.ok(index >= 0, slug);
        assert.equal(headings[index + 1], '主なプロパティ', slug);
        assert.ok(source.lastIndexOf('<!-- lumyte:example') < source.indexOf('## Playground'), slug);
    }
});

test('chart Navigation has a discoverable guide covering gestures and range ownership', async () => {
    const navigation = await readFile(new URL('tools/docs/Lumyte.Documentation.Site/SiteNavigation.cs', root), 'utf8');
    assert.ok(navigation.includes('("charts/navigation",'));
    const guide = await readFile(new URL('docs/features/ui/charts/navigation.md', root), 'utf8');
    for (const term of ['ChartNavigationAxes', 'panAxes', 'zoomAxes', 'zoomSensitivity', 'onViewportChanged', 'bounds.Value = initial', 'pinch', 'Inspection']) {
        assert.ok(guide.includes(term), term);
    }
    for (const slug of ['line-chart', 'scatter-chart']) {
        const page = await readFile(new URL(`docs/features/ui/components/${slug}.md`, root), 'utf8');
        assert.ok(page.includes('../charts/navigation.md'), slug);
        assert.ok(page.indexOf('## 範囲の操作') < page.indexOf('## 主なプロパティ'), slug);
    }
});

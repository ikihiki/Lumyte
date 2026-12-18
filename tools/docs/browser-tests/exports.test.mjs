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

test('chart playgrounds own the first example and precede property references', async () => {
    for (const slug of ['line-chart', 'scatter-chart', 'chart-scale', 'line-plot', 'scatter-plot', 'chart-legend']) {
        const source = await readFile(new URL(`docs/features/ui/components/${slug}.md`, root), 'utf8');
        const headings = [...source.matchAll(/^## (.+)$/gmu)].map(match => match[1]);
        const index = headings.indexOf('Playground');
        assert.equal(index, 0, slug);
        assert.ok(headings.indexOf('主なプロパティ') > index, slug);
        const playground = source.split(/^## /gmu)[1];
        assert.equal(playground.match(/<!-- lumyte:example /gu)?.length, 1, slug);
        assert.ok(playground.includes('kind=drawing2d -->'), slug);
        if (slug === 'line-chart') {
            for (const id of ['axes-and-legend', 'inspect-point']) {
                assert.ok(source.includes('<!-- lumyte:example id=' + id + ' kind=drawing2d -->'), id);
            }
        }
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

test('every component theme reference is tabular and lists actual typed style properties', async () => {
    const directory = new URL('docs/features/ui/components/', root);
    const files = (await readdir(directory)).filter(name => name.endsWith('.md'));
    const catalog = await readFile(new URL('docs/features/ui/components.md', root), 'utf8');
    const published = new Set([...catalog.matchAll(/components\/([a-z-]+\.md)/gu)].map(match => match[1]));
    assert.deepEqual(files.sort(), [...published].sort(), 'Every published component must be listed in the catalog');
    const navigation = await readFile(new URL('tools/docs/Lumyte.Documentation.Site/SiteNavigation.cs', root), 'utf8');
    for (const file of files) assert.ok(navigation.includes('"components/' + file.slice(0, -3) + '"'), 'Missing component navigation: ' + file);
    const sources = new Map();
    for (const module of ['Controls', 'Collections', 'Media', 'TextEditing']) {
        const path = new URL('src/UI/Lumyte.UI.' + module + '/', root);
        for (const file of (await readdir(path)).filter(name => name.endsWith('Style.cs'))) {
            sources.set(file.slice(0, -3), await readFile(new URL(file, path), 'utf8'));
        }
    }
    for (const file of files) {
        const page = await readFile(new URL(file, directory), 'utf8');
        const section = page.split('## テーマ・スタイルのリファレンス\n')[1]?.split(/\n## /u)[0];
        assert.ok(section, file);
        assert.ok(section.includes('| --- |'), file);
        for (const [, type] of section.matchAll(/`(\w+Style)\.ThemeKey`/gu)) {
            const source = sources.get(type);
            assert.ok(source, type);
            for (const [, property] of source.matchAll(/public [\w<>]+\? (\w+) \{ get;/gu)) {
                assert.ok(section.includes('| `' + property + '` |'), file + ': ' + property);
            }
            assert.ok(section.includes('役割・適用先'), file);
            assert.ok(section.includes('未指定時の標準解決値'), file);
        }
        assert.ok((section.match(/### 継承する文字設定/gu) ?? []).length <= 1, file);
    }
});

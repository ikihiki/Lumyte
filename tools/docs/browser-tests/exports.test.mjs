import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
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

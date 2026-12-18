import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import test from 'node:test';
import { verifyComponentCatalog } from './component-catalog.mjs';

const catalog = '[Button](components/button.md) [TextArea](components/text-area.md)';
const entries = ['/guides/ui/components/text-area/', '/guides/ui/map-view/', '/guides/ui/components/button/'];

test('browser component routes match the catalog independent of order and extra categories', () => {
    verifyComponentCatalog(entries, catalog);
});
for (const [label, routes] of [
    ['missing', entries.slice(1)],
    ['unexpected', [...entries, '/guides/ui/components/unknown/']],
    ['duplicate', [...entries, entries[0]]],
]) {
    test(`browser component catalog rejects ${label} routes`, () => {
        assert.throws(() => verifyComponentCatalog(routes, catalog), /match the source catalog exactly/u);
    });
}
test('browser component catalog rejects an empty catalog', () => {
    assert.throws(() => verifyComponentCatalog([], ''), /must not be empty/u);
});
test('browser catalog verifier covers every current component', async () => {
    const source = await readFile(new URL('../../../docs/features/ui/components.md', import.meta.url), 'utf8');
    const routes = [...new Set([...source.matchAll(/components\/([a-z-]+)\.md/gu)].map(match => `/guides/ui/components/${match[1]}/`))];
    verifyComponentCatalog(routes, source);
});

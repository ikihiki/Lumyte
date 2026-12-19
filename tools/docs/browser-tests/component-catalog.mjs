import assert from 'node:assert/strict';

export function verifyComponentCatalog(entries, catalog) {
    const expected = [...new Set([...catalog.matchAll(/components\/([a-z-]+)\.md/gu)].map(match => `/guides/ui/components/${match[1]}/`))].sort();
    assert.ok(expected.length > 0, 'Component catalog must not be empty');
    const actual = entries.filter(path => path.startsWith('/guides/ui/components/')).sort();
    assert.deepEqual(actual, expected, 'All standard UI components match the source catalog exactly');
}

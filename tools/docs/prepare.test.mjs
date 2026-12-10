import assert from 'node:assert/strict';
import test from 'node:test';
import { rewriteLink } from './prepare.mjs';

const sha = 'a'.repeat(40);
test('published pages link to site routes; other repository links pin the source commit', () => {
    assert.equal(rewriteLink('features/signals/README.md', 'docs/README.md', sha), '/features/signals/');
    assert.equal(rewriteLink('../../../src/Core/Lumyte.Signals/README.md#api', 'docs/features/signals/README.md', sha), `https://github.com/ikihiki/Lumyte/blob/${sha}/src/Core/Lumyte.Signals/README.md#api`);
});
test('external links and local anchors remain unchanged', () => {
    for (const text of ['https://example.com', '#anchor']) assert.equal(rewriteLink(text, 'docs/README.md', sha), text);
});
test('invalid source identity and escaping links fail', () => {
    assert.throws(() => rewriteLink('', 'docs/README.md', 'main'));
    assert.throws(() => rewriteLink('../../secret', 'docs/README.md', sha));
});

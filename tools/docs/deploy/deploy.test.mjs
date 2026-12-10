import assert from 'node:assert/strict';
import { mkdtemp, mkdir, rm, symlink, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { plan } from './plan.mjs';
import { validate } from './validate.mjs';
const repo = 'ikihiki/Lumyte', sha = 'a'.repeat(40);
const run = { workflow_id: 1, path: '.github/workflows/documentation-site.yml', status: 'completed', conclusion: 'success', head_repository: { full_name: repo }, head_sha: sha, head_branch: 'example', event: 'pull_request' };
const pr = { number: 222, state: 'open', base: { ref: 'main', repo: { full_name: repo } }, head: { sha, ref: 'example', repo: { full_name: repo } } };
test('only a current same-repository PR or current main build can publish', () => {
    assert.deepEqual(plan(run, 1, repo, pr), { branch: 'pr-222', sha, pr: 222 });
    assert.equal(plan({ ...run, event: 'push', head_branch: 'main' }, 1, repo, { sha }).branch, 'main');
    for (const changed of [{ ...run, conclusion: 'failure' }, { ...run, workflow_id: 2 }, { ...run, head_repository: { full_name: 'fork/Lumyte' } }, { ...run, event: 'workflow_dispatch' }]) assert.throws(() => plan(changed, 1, repo, pr));
    for (const changed of [{ ...pr, state: 'closed' }, { ...pr, head: { ...pr.head, sha: 'b'.repeat(40) } }, { ...pr, head: { ...pr.head, repo: { full_name: 'fork/Lumyte' } } }]) assert.throws(() => plan(run, 1, repo, changed));
});
test('artifact validation rejects executable/config payloads, directories and links', async () => {
    for (const malicious of ['_worker.js', '_headers', 'wrangler.json', 'index.js', '.env', 'nested-link']) {
        const directory = await mkdtemp(join(tmpdir(), 'lumyte-docs-'));
        try {
            await writeFile(join(directory, 'index.html'), '<h1>Docs</h1>');
            if (malicious === 'nested-link') await symlink('/etc', join(directory, malicious));
            else await writeFile(join(directory, malicious), 'untrusted');
            await assert.rejects(validate(directory));
        } finally { await rm(directory, { recursive: true, force: true }); }
    }
});
test('valid static output gets trusted headers', async () => {
    const directory = await mkdtemp(join(tmpdir(), 'lumyte-docs-'));
    try {
        await mkdir(join(directory, 'features'));
        await writeFile(join(directory, 'index.html'), '<h1>Docs</h1>');
        await writeFile(join(directory, 'features', 'site.css'), 'body{}');
        assert.equal((await validate(directory)).count, 2);
    } finally { await rm(directory, { recursive: true, force: true }); }
});

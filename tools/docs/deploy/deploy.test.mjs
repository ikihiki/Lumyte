import assert from 'node:assert/strict';
import { mkdtemp, mkdir, readFile, rm, symlink, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { currentPlan, deploymentLinks, plan, publicationOutputs, selectArtifact } from './plan.mjs';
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
test('stacked PRs publish previews without relaxing repository or production guards', () => {
    const stacked = { ...pr, base: { ...pr.base, ref: 'feat/observatory-interactions' } };
    assert.deepEqual(plan(run, 1, repo, stacked), { branch: 'pr-222', sha, pr: 222 });
    for (const base of [{ ...stacked.base, repo: { full_name: 'fork/Lumyte' } },
        { ...stacked.base, ref: '' }, { repo: { full_name: repo } }]) {
        assert.throws(() => plan(run, 1, repo, { ...stacked, base }));
    }
    assert.throws(() => plan({ ...run, event: 'push' }, 1, repo, { sha }));
    const request = publicationRequest(run, [stacked]);
    const endpoints = [];
    assert.equal(currentPlan(repo, 123, (repository, endpoint) => {
        endpoints.push(endpoint);
        return request(repository, endpoint);
    }).branch, 'pr-222');
    assert.ok(endpoints.includes('pulls?state=open&head=ikihiki%3Aexample'));
    assert.ok(endpoints.every(endpoint => !endpoint.includes('base=')));
    assert.match(publicationOutputs(repo, 123, request), /branch=pr-222\n/u);
});
test('artifact validation rejects executable/config payloads, directories and links', async () => {
    for (const malicious of ['_worker.js', '_worker.js.br', '_headers', '_redirects', 'wrangler.json', 'wrangler.toml', 'package.json', '.env', 'nested-link', 'functions']) {
        const directory = await mkdtemp(join(tmpdir(), 'lumyte-docs-'));
        try {
            await writeFile(join(directory, 'index.html'), '<h1>Docs</h1>');
            if (malicious === 'nested-link') await symlink('/etc', join(directory, malicious));
            else if (malicious === 'functions') await mkdir(join(directory, malicious));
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

test('the trusted .NET browser asset layout is accepted, but server code is not', async () => {
    const directory = await mkdtemp(join(tmpdir(), 'lumyte-wasm-'));
    try {
        await mkdir(join(directory, 'interactive', '_framework'), {recursive: true});
        await writeFile(join(directory, 'index.html'), '<h1>Docs</h1>');
        await writeFile(join(directory, 'interactive', '_framework', 'dotnet.js'), 'export {};');
        await writeFile(join(directory, 'interactive', '_framework', 'dotnet.native.wasm'), 'fixture');
        assert.equal((await validate(directory)).count, 3);
        const policy = await readFile(join(directory, '_headers'), 'utf8');
        assert.match(policy, /script-src 'self' 'wasm-unsafe-eval'/u);
        assert.match(policy, /frame-ancestors 'self'/u);
        assert.doesNotMatch(policy, /'unsafe-eval'|script-src[^;]*'unsafe-inline'/u);
    } finally { await rm(directory, {recursive: true, force: true}); }
});

test('DocFX theme assets are accepted without weakening script policy', async () => {
    const directory = await mkdtemp(join(tmpdir(), 'lumyte-docfx-'));
    try {
        for (const name of ['index.html', 'logo.svg', 'favicon.ico', 'icons.woff', 'icons.woff2']) await writeFile(join(directory, name), 'fixture');
        assert.equal((await validate(directory)).count, 5);
        const policy = await readFile(join(directory, '_headers'), 'utf8');
        assert.match(policy, /font-src 'self'/u);
        assert.doesNotMatch(policy, /script-src[^;]*'unsafe-inline'/u);
    } finally { await rm(directory, {recursive: true, force: true}); }
});

test('main freshness check uses bounded ref metadata, never commit patches', () => {
    const mainRun = { ...run, event: 'push', head_branch: 'main' };
    const endpoints = [];
    const request = (repository, endpoint) => {
        assert.equal(repository, repo);
        endpoints.push(endpoint);
        if (endpoint === 'actions/runs/123') return mainRun;
        if (endpoint === 'actions/workflows/documentation-site.yml') return { id: 1 };
        if (endpoint === 'git/ref/heads/main') return { object: { sha } };
        throw new Error('Unexpected endpoint: ' + endpoint);
    };
    assert.equal(currentPlan(repo, 123, request).sha, sha);
    assert.deepEqual(endpoints, ['actions/runs/123', 'actions/workflows/documentation-site.yml', 'git/ref/heads/main']);
    assert.match(currentPlan(repo, 123, (repository, endpoint) =>
        endpoint === 'git/ref/heads/main' ? { object: { sha: 'b'.repeat(40) } } : request(repository, endpoint)).skip, /advanced/u);
});

test('browser documentation transport accepts observed Wasm size but remains bounded', () => {
    const artifact = { id: 1, name: 'documentation-site', expired: false, size_in_bytes: 43385520 };
    assert.equal(selectArtifact([artifact]).id, 1);
    for (const size of [0, -1, 64 * 1024 * 1024 + 1, NaN, undefined])
        assert.throws(() => selectArtifact([{ ...artifact, size_in_bytes: size }]));
    assert.throws(() => selectArtifact([{ ...artifact, expired: true }]));
    assert.throws(() => selectArtifact([artifact, artifact]));
    assert.throws(() => selectArtifact([]));
});


test('PR preview links use the verified stable alias, not the first hash URL', () => {
    const output = 'Deployment complete! https://69115386.lumyte-docs.pages.dev\nDeployment alias URL: https://pr-242.lumyte-docs.pages.dev';
    assert.deepEqual(deploymentLinks(output, 'lumyte-docs', 'pr-242'), {
        url: 'https://pr-242.lumyte-docs.pages.dev', deploymentUrl: 'https://69115386.lumyte-docs.pages.dev',
    });
    const updated = output.replaceAll('69115386', 'abcdef12');
    assert.equal(deploymentLinks(updated, 'lumyte-docs', 'pr-242').url, deploymentLinks(output, 'lumyte-docs', 'pr-242').url);
    assert.throws(() => deploymentLinks(output, 'lumyte-docs', 'pr-243'));
    assert.throws(() => deploymentLinks(output.split('\n')[0], 'lumyte-docs', 'pr-242'));
});

test('Pages links reject foreign hosts, misleading suffixes and unverified output', () => {
    for (const output of ['', 'https://69115386.other.pages.dev',
        'https://69115386.lumyte-docs.pages.dev.evil.example',
        'https://69115386.lumyte-docs.pages.dev@evil.example',
        'https://69115386.lumyte-docs.pages.dev/path',
        'https://69115386.lumyte-docs.pages.dev?redirect=evil']) {
        assert.throws(() => deploymentLinks(output, 'lumyte-docs', 'main'));
    }
    assert.throws(() => deploymentLinks('', 'bad/project', 'main'));
    assert.throws(() => deploymentLinks('', 'lumyte-docs', 'pr-0'));
    assert.throws(() => deploymentLinks('', 'lumyte-docs', 'feature/arbitrary'));
    assert.equal(deploymentLinks('https://69115386.lumyte-docs.pages.dev', 'lumyte-docs', 'main').url,
        'https://lumyte-docs.pages.dev');
});


test('deployment notification passes the trusted planned branch to alias verification', async () => {
    const workflow = await readFile(new URL('../../../.github/workflows/documentation-deploy.yml', import.meta.url), 'utf8');
    assert.match(workflow, /SOURCE_BRANCH: \$\{\{ steps\.plan\.outputs\.branch \}\}/u);
    assert.match(workflow, /deploymentLinks\(output, process\.env\.CF_PROJECT, process\.env\.SOURCE_BRANCH\)/u);
    assert.match(workflow, /Documentation preview: \$\{url\}/u);
    assert.match(workflow, /addLink\('This deployment', deploymentUrl\)/u);
});


function publicationRequest(source = run, pulls = [pr], currentSha = sha) {
    return (repository, endpoint) => {
        assert.equal(repository, repo);
        if (endpoint === 'actions/runs/123') return { id: 123, ...source };
        if (endpoint === 'actions/workflows/documentation-site.yml') return { id: 1 };
        if (endpoint.startsWith('pulls?')) return pulls;
        if (endpoint === 'git/ref/heads/main') return { object: { sha: currentSha } };
        if (endpoint === 'actions/runs/123/artifacts') return { artifacts: [
            { id: 456, name: 'documentation-site', expired: false, size_in_bytes: 1024 },
        ] };
        throw new Error('Unexpected endpoint: ' + endpoint);
    };
}

test('closed or updated PR builds skip without looking up artifacts', () => {
    for (const pulls of [[], [{ ...pr, head: { ...pr.head, sha: 'b'.repeat(40) } }]]) {
        const request = publicationRequest(run, pulls);
        assert.equal(publicationOutputs(repo, 123, (repository, endpoint) => {
            assert.ok(!endpoint.endsWith('/artifacts'));
            return request(repository, endpoint);
        }), 'publish=false\n');
    }
});

test('stale main skips while current main and PR expose explicit publishing outputs', () => {
    const main = { ...run, event: 'push', head_branch: 'main' };
    assert.equal(publicationOutputs(repo, 123, publicationRequest(main, [], 'b'.repeat(40))), 'publish=false\n');
    for (const source of [run, main]) {
        const output = publicationOutputs(repo, 123, publicationRequest(source));
        assert.match(output, /^publish=true\n/u);
        assert.match(output, /artifact_id=456\n/u);
        assert.match(output, source === run ? /branch=pr-222\n/u : /branch=main\n/u);
    }
});

test('ambiguous targets, invalid builds and API errors still fail closed', () => {
    assert.throws(() => publicationOutputs(repo, 123, publicationRequest(run, [pr, pr])), /unique/u);
    for (const source of [{ ...run, conclusion: 'failure' }, { ...run, workflow_id: 2 },
        { ...run, head_repository: { full_name: 'fork/Lumyte' } },
        { ...run, event: 'workflow_dispatch' }]) {
        assert.throws(() => publicationOutputs(repo, 123, publicationRequest(source, [])));
    }
    assert.throws(() => publicationOutputs(repo, 123, () => { throw new Error('API unavailable'); }), /API unavailable/u);
});

test('a PR closing between initial planning and the final check disables publishing', () => {
    assert.match(publicationOutputs(repo, 123, publicationRequest()), /^publish=true/u);
    assert.equal(publicationOutputs(repo, 123, publicationRequest(run, [])), 'publish=false\n');
});

test('every downstream deployment step is gated, including the freshness race', async () => {
    const workflow = await readFile(new URL('../../../.github/workflows/documentation-deploy.yml', import.meta.url), 'utf8');
    const steps = workflow.split(/\n      - /u);
    const downstream = steps.slice(steps.findIndex(step => step.includes('id: plan')) + 1);
    assert.equal(downstream.length, 6);
    for (const step of downstream) assert.match(step, /if: steps\.plan\.outputs\.publish == 'true'/u);
    assert.match(workflow, /id: freshness/u);
    for (const step of downstream.filter(step => step.startsWith('name: Publish') || step.startsWith('name: Link')))
        assert.match(step, /&& steps\.freshness\.outputs\.publish == 'true'/u);
});

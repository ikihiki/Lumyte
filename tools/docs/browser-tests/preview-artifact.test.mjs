import assert from 'node:assert/strict';
import test from 'node:test';
import { previewArtifact } from './preview-artifact.mjs';

const pr = { number: 7, head: { sha:'a'.repeat(40), ref:'docs', repo:{ full_name:'owner/project' } } };
const run = {
    id: 31, path: '.github/workflows/documentation-site.yml', event: 'pull_request',
    status: 'completed', conclusion: 'success', head_repository: pr.head.repo,
    head_sha: pr.head.sha, head_branch: pr.head.ref, pull_requests: [{number:pr.number}],
};
const site = { id: 101, name: 'documentation-site', size_in_bytes: 1024 };

function find(runs, artifacts = [site]) {
    return previewArtifact(pr, path => {
        if (path === 'actions/workflows/documentation-site.yml/runs?event=pull_request&per_page=100&head_sha=' + pr.head.sha) {
            return { workflow_runs:runs };
        }
        assert.equal(path, 'actions/runs/31/artifacts');
        return { artifacts };
    });
}

test('read exactly one matching preview and ignore unrelated proof files', () => {
    assert.deepEqual(find([run], [site, {name:'documentation-browser-proof'}]), {run:31, artifact:101});
    assert.deepEqual(find([{...run, pull_requests:[]}]), {run:31, artifact:101});
});

test('never substitute another PR, workflow, ref, SHA or repository', () => {
    for (const change of [
        {event:'push'}, {path:'.github/workflows/other.yml'}, {head_sha:'b'.repeat(40)},
        {head_branch:'other'}, {head_repository:{full_name:'other/fork'}}, {pull_requests:[{number:3}]},
    ]) assert.equal(find([{...run, ...change}]), null);
});

test('prefer the newest matching run, including cancellation and failure', () => {
    assert.equal(find([]), null);
    assert.equal(find([run, {...run, id:32, status:'in_progress'}]), null);
    for (const conclusion of ['failure','cancelled','timed_out']) {
        assert.throws(() => find([run, {...run, id:32, conclusion}]), /did not succeed/);
    }
});

test('reject absent, ambiguous, expired and invalid artifacts', () => {
    for (const artifacts of [[], [site, site], [{...site, expired:true}], [{...site, size_in_bytes: 0}], [{...site, id:'unknown'}]]) {
        assert.throws(() => find([run], artifacts), /artifact/);
    }
});

// Read-only handoff between two pull_request workflows, never a privileged
// workflow_run checkout. The default branch's publisher has its own checks.
import { appendFileSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';
import { fileURLToPath } from 'node:url';
import { api, selectArtifact } from '../deploy/plan.mjs';

export function previewArtifact(pr, request) {
    const { sha, ref, repo } = pr.head;
    if (!/^[a-f0-9]{40}$/u.test(sha) || !repo?.full_name || !ref || !Number.isSafeInteger(pr.number)) {
        throw new Error('Invalid pull request identity.');
    }
    const { workflow_runs: runs } = request('actions/workflows/documentation-site.yml/runs?event=pull_request&per_page=100&head_sha=' + sha);
    const run = runs.filter(item => item.event === 'pull_request' && item.head_sha === sha &&
        item.path === '.github/workflows/documentation-site.yml' && item.head_branch === ref &&
        item.head_repository?.full_name === repo.full_name &&
        (!item.pull_requests?.length || item.pull_requests.some(p => p.number === pr.number)))
        .sort((a, b) => b.id - a.id)[0];
    if (!run || run.status !== 'completed') return null;
    if (!Number.isSafeInteger(run.id) || run.id <= 0 || run.conclusion !== 'success') {
        throw new Error('Documentation site did not succeed: ' + run.conclusion);
    }
    const artifact = selectArtifact(request(`actions/runs/${run.id}/artifacts`).artifacts);
    if (!Number.isSafeInteger(artifact.id) || artifact.id <= 0) throw new Error('Invalid artifact ID.');
    return { run: run.id, artifact: artifact.id };
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
    const { pull_request: pr } = JSON.parse(readFileSync(process.env.GITHUB_EVENT_PATH, 'utf8'));
    const request = path => api(process.env.GITHUB_REPOSITORY, path);
    const deadline = Date.now() + 30 * 60_000;
    for (;;) {
        const result = previewArtifact(pr, request);
        if (result) {
            console.log('Testing preview from run', result.run, 'artifact', result.artifact, 'for', pr.head.sha);
            appendFileSync(process.env.GITHUB_OUTPUT, `run=${result.run}\nartifact=${result.artifact}\n`);
            break;
        }
        if (Date.now() >= deadline) throw new Error('Timed out waiting for the matching documentation site.');
        console.log('Waiting for Documentation site:', pr.head.sha);
        await delay(20_000);
    }
}

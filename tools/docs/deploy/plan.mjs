import { execFileSync } from 'node:child_process';
import { appendFileSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

function verifyRun(run, workflowId, repository) {
    if (run.workflow_id !== workflowId || run.path !== '.github/workflows/documentation-site.yml' ||
        run.status !== 'completed' || run.conclusion !== 'success' ||
        run.head_repository?.full_name !== repository || !/^[a-f0-9]{40}$/u.test(run.head_sha)) {
        throw new Error('Only successful same-repository documentation builds can publish.');
    }
}

export function plan(run, workflowId, repository, target) {
    verifyRun(run, workflowId, repository);
    if (run.event === 'push' && run.head_branch === 'main' && target.sha === run.head_sha) {
        return { branch: 'main', sha: run.head_sha, pr: 0 };
    }
    if (run.event === 'pull_request' && target.state === 'open' && typeof target.base?.ref === 'string' && target.base.ref.length > 0 &&
        target.base?.repo?.full_name === repository && target.head?.repo?.full_name === repository &&
        target.head.sha === run.head_sha && target.head.ref === run.head_branch &&
        Number.isSafeInteger(target.number) && target.number > 0) {
        return { branch: `pr-${target.number}`, sha: run.head_sha, pr: target.number };
    }
    throw new Error('Refusing a fork, closed PR, unsupported event or stale source commit.');
}

// Accept only the expected Pages origin, never a suffix match or a URL guessed
// after an unsuccessful deployment. PR aliases must appear in Wrangler's output.
export function deploymentLinks(output, project, branch) {
    if (!/^[a-z0-9][a-z0-9-]*$/u.test(project) || !/^(?:main|pr-[1-9][0-9]*)$/u.test(branch)) {
        throw new Error('Invalid Pages project or branch.');
    }
    const urls = (output.match(/https:\/\/[^\s<>"`]+/gu) || []).filter(value => {
        try {
            const url = new URL(value);
            return url.protocol === 'https:' && !url.username && !url.password && !url.port &&
                url.pathname === '/' && !url.search && !url.hash &&
                url.hostname.endsWith(`.${project}.pages.dev`) &&
                /^[a-z0-9-]+$/u.test(url.hostname.slice(0, -`.${project}.pages.dev`.length));
        } catch { return false; }
    });
    const deploymentUrl = urls.find(value => /^[a-f0-9]{8}\./u.test(new URL(value).hostname));
    if (!deploymentUrl) throw new Error('No verified deployment URL returned.');
    const url = branch === 'main' ? `https://${project}.pages.dev` : `https://${branch}.${project}.pages.dev`;
    if (branch !== 'main' && !urls.includes(url)) throw new Error('Expected PR deployment alias was not returned.');
    return { url, deploymentUrl };
}

export function api(repository, endpoint) {
    return JSON.parse(execFileSync('gh', ['api', `repos/${repository}/${endpoint}`], { encoding: 'utf8' }));
}

export function currentPlan(repository, runId, request = api) {
    if (!/^[A-Za-z0-9_.-]+\/[A-Za-z0-9_.-]+$/u.test(repository) || !/^\d+$/u.test(String(runId))) throw new Error('Invalid run identity.');
    const run = request(repository, `actions/runs/${runId}`);
    const workflow = request(repository, 'actions/workflows/documentation-site.yml');
    verifyRun(run, workflow.id, repository);
    let target;
    if (run.event === 'pull_request') {
        const pulls = request(repository, `pulls?state=open&head=${encodeURIComponent(repository.split('/')[0] + ':' + run.head_branch)}`);
        const matching = pulls.filter(pr => pr.head?.sha === run.head_sha);
        if (matching.length === 0) return { skip: 'No current open PR matches this build.' };
        if (matching.length !== 1) throw new Error('No unique current same-repository PR for this build.');
        [target] = matching;
    } else if (run.event === 'push' && run.head_branch === 'main') {
        // A commit response includes patches and can exceed execFileSync's buffer.
        // The ref endpoint returns only bounded metadata, including the current SHA.
        target = { sha: request(repository, 'git/ref/heads/main').object.sha };
        if (target.sha !== run.head_sha) return { skip: 'The main branch has advanced since this build.' };
    } else {
        throw new Error('Unsupported documentation build event or branch.');
    }
    return { run, ...plan(run, workflow.id, repository, target) };
}

// Compressed browser Wasm assets can exceed 32 MiB. Bound transport separately
// from validate.mjs's expanded total, per-file and static-only checks.
export function selectArtifact(artifacts) {
    const matching = artifacts.filter(item => item.name === 'documentation-site' && !item.expired);
    if (matching.length !== 1 || !Number.isSafeInteger(matching[0].size_in_bytes) ||
        matching[0].size_in_bytes <= 0 || matching[0].size_in_bytes > 64 * 1024 * 1024) {
        throw new Error('Expected one documentation-site artifact of at most 64 MiB.');
    }
    return matching[0];
}

export function publicationOutputs(repository, runId, request = api) {
    const result = currentPlan(repository, runId, request);
    if (result.skip) {
        console.log('Skipping documentation deployment: ' + result.skip);
        return 'publish=false\n';
    }
    const artifact = selectArtifact(request(repository, `actions/runs/${result.run.id}/artifacts`).artifacts);
    return `publish=true\nrun_id=${result.run.id}\nartifact_id=${artifact.id}\nbranch=${result.branch}\nsha=${result.sha}\npr=${result.pr}\n`;
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
    const event = JSON.parse(readFileSync(process.env.GITHUB_EVENT_PATH, 'utf8'));
    appendFileSync(process.env.GITHUB_OUTPUT,
        publicationOutputs(process.env.GITHUB_REPOSITORY, event.workflow_run.id));
}

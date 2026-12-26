// Discover existing transport archives in Git ancestry order; never relax artifact validation.
const {execFileSync} = require('node:child_process');

module.exports = async ({github, context, core, prefix = process.env.CACHE_PREFIX}) => {
    if (!/^[a-zA-Z0-9_-]+$/.test(prefix || '')) throw new Error('Invalid cache prefix.');
    const head = execFileSync('git', ['rev-parse', '--verify', 'HEAD'], {encoding: 'utf8'}).trim();
    const history = execFileSync('git', ['rev-list', '--topo-order', head, '--'],
        {encoding: 'utf8', maxBuffer: 64 * 1024 * 1024}).trim().split(/\r?\n/);
    if (!history.every(commit => /^([0-9a-f]{40}|[0-9a-f]{64})$/.test(commit))) {
        throw new Error('Invalid Git history.');
    }
    core.setOutput('head', head);
    core.setOutput('restore-keys', '');
    const refs = [...new Set([context.ref,
        context.payload.repository?.default_branch && `refs/heads/${context.payload.repository.default_branch}`,
        context.payload.pull_request?.base?.ref && `refs/heads/${context.payload.pull_request.base.ref}`]
        .filter(Boolean))];
    const available = new Set();
    try {
        for (const ref of refs) {
            const caches = await github.paginate(github.rest.actions.getActionsCacheList, {
                ...context.repo, ref, key: `${prefix}-`, per_page: 100
            });
            for (const cache of caches) {
                if (cache.ref === ref && cache.key.startsWith(`${prefix}-`)) available.add(cache.key);
            }
        }
    } catch (error) {
        // Cache transport is optional; a denied listing must not select unrelated branches.
        if (error.status !== 403 && error.status !== 404) throw error;
        core.warning(`Cache catalog unavailable (${error.status}); continuing with a cache miss.`);
        return;
    }
    const commits = new Set(history);
    const existing = new Set();
    for (const key of available) {
        const commit = key.slice(prefix.length + 1).split('-')[0];
        if (commits.has(commit)) existing.add(commit);
    }
    const nearest = history.find(commit => existing.has(commit));
    if (nearest) {
        // One prefix permits Actions Cache to choose the newest archive only within this commit.
        core.setOutput('restore-keys', `${prefix}-${nearest}-`);
        core.info(`Nearest available cache revision: ${nearest}`);
    } else {
        core.info(`No cache found in ${history.length} reachable Git revisions.`);
    }
};

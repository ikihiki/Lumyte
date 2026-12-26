"""Execute Git ancestry archive selection against real Git repositories."""
import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest

SCRIPT = Path(__file__).parent / 'artifact-cache-history.cjs'
DRIVER = r'''
const select = require(process.argv[1]);
const fixture = JSON.parse(process.env.CACHE_FIXTURE);
const output = {}, requests = [], warnings = [];
const github = {rest: {actions: {getActionsCacheList: 'list'}},
    paginate: async (method, params) => {
        requests.push(params);
        if (fixture.status) {const error = new Error('denied'); error.status = fixture.status; throw error;}
        return fixture.caches;
    }};
select({github, prefix: fixture.prefix || 'artifacts-fixture', context: {
    repo: {owner: 'owner', repo: 'repo'}, ref: 'refs/pull/1/merge',
    payload: {repository: {default_branch: 'main'}, pull_request: {base: {ref: 'base'}}}
}, core: {setOutput: (k,v) => output[k] = v, info: () => {}, warning: v => warnings.push(v)}})
.then(() => console.log(JSON.stringify({output, requests, warnings})))
.catch(error => {console.error(error.message); process.exitCode = 1;});
'''


class ArtifactCacheHistoryTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        self.git('init', '-q')
        self.git('config', 'user.name', 'Fixture')
        self.git('config', 'user.email', 'f@example.invalid')
        self.parent = self.commit('base')
        self.git('checkout', '-qb', 'sibling')
        self.sibling = self.commit('sibling')
        self.git('checkout', '-q', self.parent)
        self.head = self.commit('selected')

    def git(self, *args):
        return subprocess.check_output(['git', *args], cwd=self.root, text=True).strip()

    def commit(self, name):
        self.git('commit', '--allow-empty', '-qm', name)
        return self.git('rev-parse', 'HEAD')

    def cache(self, commit, ref='refs/heads/main', prefix='artifacts-fixture'):
        return {'key': f'{prefix}-{commit}-job-123-1', 'ref': ref}

    def run_selector(self, caches=(), **fixture):
        result = subprocess.run(['node', '-e', DRIVER, str(SCRIPT.resolve())], cwd=self.root,
                                env=dict(os.environ, CACHE_FIXTURE=json.dumps({'caches': caches, **fixture})),
                                text=True, capture_output=True)
        return result

    def selected(self, caches=(), **fixture):
        result = self.run_selector(caches, **fixture)
        self.assertEqual(result.returncode, 0, result.stderr)
        return json.loads(result.stdout)

    def test_nearest_reachable_revision_wins_not_catalog_order(self):
        data = self.selected([self.cache(self.parent), self.cache(self.sibling), self.cache(self.head)])
        self.assertEqual(data['output'], {'head': self.head, 'restore-keys': f'artifacts-fixture-{self.head}-'})
        self.assertEqual([r['ref'] for r in data['requests']],
                         ['refs/pull/1/merge', 'refs/heads/main', 'refs/heads/base'])
        self.assertTrue(all(r['key'] == 'artifacts-fixture-' and r['per_page'] == 100
                            for r in data['requests']))

    def test_old_ancestor_remains_discoverable_beyond_ten_revisions(self):
        for i in range(25):
            self.head = self.commit(str(i))
        data = self.selected([self.cache(self.parent)])
        keys = data['output']['restore-keys'].splitlines()
        self.assertEqual(keys, [f'artifacts-fixture-{self.parent}-'])
        self.assertLessEqual(len(keys) + 1, 10)

    def test_unrelated_ref_and_toolchain_and_sibling_never_selected(self):
        data = self.selected([self.cache(self.head, ref='refs/heads/other'),
                              self.cache(self.head, prefix='different-sdk'), self.cache(self.sibling)])
        self.assertEqual(data['output']['restore-keys'], '')

    def test_pr_base_and_current_merge_scopes_can_be_selected(self):
        for ref in ['refs/heads/base', 'refs/pull/1/merge']:
            with self.subTest(ref=ref):
                data = self.selected([self.cache(self.parent, ref=ref)])
                self.assertEqual(data['output']['restore-keys'], f'artifacts-fixture-{self.parent}-')

    def test_empty_or_denied_catalog_is_a_miss_not_unrelated_fallback(self):
        self.assertEqual(self.selected()['output']['restore-keys'], '')
        for status in [403, 404]:
            data = self.selected([self.cache(self.head)], status=status)
            self.assertEqual(data['output']['restore-keys'], '')
            self.assertEqual(len(data['warnings']), 1)
        self.assertNotEqual(self.run_selector(status=500).returncode, 0)

    def test_invalid_prefix_cannot_inject_action_outputs(self):
        result = self.run_selector(prefix='bad\noutput=value')
        self.assertNotEqual(result.returncode, 0)
        self.assertIn('Invalid cache prefix', result.stderr)
        self.assertEqual(result.stdout, '')


if __name__ == '__main__':
    unittest.main()

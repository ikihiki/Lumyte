"""Execute the Git ancestry cache lookup helper against a real repository."""
import os
from pathlib import Path
import subprocess
import tempfile
import unittest

SCRIPT = Path(__file__).parent / 'artifact-cache-history.sh'


class ArtifactCacheHistoryTests(unittest.TestCase):
    def test_only_reachable_commits_are_emitted_newest_first(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            def git(*args):
                return subprocess.check_output(['git', *args], cwd=root, text=True).strip()
            git('init', '-q')
            git('-c', 'user.name=Fixture', '-c', 'user.email=f@example.invalid', 'commit', '--allow-empty', '-qm', 'base')
            parent = git('rev-parse', 'HEAD')
            git('checkout', '-qb', 'unrelated')
            git('-c', 'user.name=Fixture', '-c', 'user.email=f@example.invalid', 'commit', '--allow-empty', '-qm', 'sibling')
            sibling = git('rev-parse', 'HEAD')
            git('checkout', '-q', parent)
            git('-c', 'user.name=Fixture', '-c', 'user.email=f@example.invalid', 'commit', '--allow-empty', '-qm', 'selected')
            head = git('rev-parse', 'HEAD')
            output = root / 'output'
            result = subprocess.run(['bash', str(SCRIPT.resolve())], cwd=root,
                                    env=dict(os.environ, CACHE_PREFIX='artifacts-fixture', GITHUB_OUTPUT=str(output)),
                                    text=True, capture_output=True)
            self.assertEqual(result.returncode, 0, result.stderr)
            lines = output.read_text().splitlines()
            self.assertEqual([line for line in lines if line.startswith('artifacts-fixture-')],
                             ['artifacts-fixture-' + head + '-', 'artifacts-fixture-' + parent + '-'])
            self.assertNotIn(sibling, output.read_text())
            self.assertEqual(lines[0], 'head=' + head)

    def test_invalid_prefix_cannot_inject_action_outputs(self):
        with tempfile.TemporaryDirectory() as temporary:
            output = Path(temporary) / 'output'
            result = subprocess.run(['bash', str(SCRIPT.resolve())], cwd=temporary,
                                    env=dict(os.environ, CACHE_PREFIX='bad\noutput=value', GITHUB_OUTPUT=str(output)),
                                    text=True, capture_output=True)
            self.assertEqual(result.returncode, 2)
            self.assertFalse(output.exists())


if __name__ == '__main__':
    unittest.main()

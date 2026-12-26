"""Check native GitHub job containers and execute their one-time initialization."""
import os
from pathlib import Path
import subprocess
import tempfile
import unittest
import yaml

ROOT = Path(__file__).resolve().parents[2]
ACTION = ROOT / '.github/actions/initialize-ci/action.yml'


class CpuContainerTests(unittest.TestCase):
    def run_initializer(self, image='', mode='test', gpu_runtime=True):
        scratch = tempfile.TemporaryDirectory(prefix='lumyte-job-container-')
        self.addCleanup(scratch.cleanup)
        root = Path(scratch.name)
        setup = root / 'tools/setup'
        setup.mkdir(parents=True)
        (setup / 'activate.sh').write_text('export HOST_FALLBACK_PROBE=activated\n')
        (setup / 'environment.sh').write_text('export INITIALIZER_ENVIRONMENT=1\nexport LUMYTE_ENV_ROOT="${LUMYTE_ENV_ROOT:-' + str(root / 'opt/lumyte/dev-env') + '}"\n')
        opt = root / 'opt/lumyte'
        (opt / 'dev-env/mise-bin').mkdir(parents=True)
        (opt / 'dev-env/mise-bin/mise').write_text('#!/bin/sh\nexit 0\n')
        (opt / 'dev-env/mise-bin/mise').chmod(0o755)
        (opt / 'dev-env/nuget-packages').mkdir()
        (opt / 'dev-env/nuget-packages/package.marker').write_text('dependency')
        if gpu_runtime:
            (opt / 'dev-env/dxc').mkdir()
            (opt / 'dev-env/dxc/library.marker').write_text('compiler')
            (opt / 'dev-env/lavapipe.json').write_text('{}')
        (opt / 'prebuilt-cargo/native').mkdir(parents=True)
        (opt / 'prebuilt-cargo/native/manifest.json').write_text('{}')
        (opt / 'prebuilt-wgpu-inputs').mkdir()
        cache_tool = root / 'tools/ci/container/cargo-prebuilt.py'
        cache_tool.parent.mkdir(parents=True)
        cache_tool.write_text('import os\nfrom pathlib import Path\n'
                              'root = Path(__file__).resolve().parents[3]\n'
                              'assert os.environ["CARGO_HOME"] == str(root / "opt/lumyte/cargo")\n'
                              'assert os.environ["RUSTUP_HOME"] == str(root / "opt/lumyte/rustup")\n'
                              '(root / "seed-probed").touch()\n')
        (root / 'bin').mkdir()
        (root / 'bin/dotnet').write_text('#!/bin/sh\nprintf "10.0.403\\n"\n')
        (root / 'bin/dotnet').chmod(0o755)
        (root / 'tmp').mkdir()
        (root / 'home').mkdir()
        script = (ROOT / 'tools/setup/activate-ci.sh').read_text()
        script = script.replace('/opt/lumyte', str(opt))
        env = {**os.environ, 'BASH_ENV': '', 'HOME': str(root / 'home'),
               'PATH': str(root / 'bin') + os.pathsep + os.environ['PATH'],
               'GITHUB_WORKSPACE': str(root), 'RUNNER_TEMP': str(root / 'tmp'),
               'GITHUB_ENV': str(root / 'github-env'), 'LUMYTE_CI_IMAGE': image,
               'LUMYTE_CONTAINER_MODE': mode, 'LUMYTE_PREBUILT_CONSUMER': '1',
               'GITHUB_TOKEN': 'must-not-be-persisted',
               'CARGO_HOME': str(root / 'workspace-cargo'), 'RUSTUP_HOME': str(root / 'workspace-rustup')}
        result = subprocess.run(['bash', '-euo', 'pipefail', '-c', script],
                                cwd=root, env=env, text=True, capture_output=True)
        return root, env, result

    def test_explicit_host_fallback_preserves_consumer_guard(self):
        root, env, result = self.run_initializer()
        self.assertEqual(result.returncode, 0, result.stderr)
        env['BASH_ENV'] = str(root / 'tmp/lumyte-job-env.sh')
        probe = subprocess.run(['bash', '-c', 'printf "%s:%s" "$HOST_FALLBACK_PROBE" "$LUMYTE_PREBUILT_CONSUMER"'],
                               cwd=root, env=env, text=True, capture_output=True)
        self.assertEqual(probe.returncode, 0, probe.stderr)
        self.assertEqual(probe.stdout, 'activated:1')

    def test_documentation_fingerprint_trusts_only_the_checked_out_repository_before_git(self):
        import shutil
        with tempfile.TemporaryDirectory(prefix='lumyte-docs-ownership-') as temporary:
            root = Path(temporary)
            (root / 'home').mkdir()
            (root / 'tools/ci').mkdir(parents=True)
            shutil.copyfile(ROOT / 'tools/ci/documentation_cache.py', root / 'tools/ci/documentation_cache.py')
            env = dict(os.environ, HOME=str(root / 'home'), GIT_TEST_ASSUME_DIFFERENT_OWNER='1',
                       GITHUB_WORKSPACE=str(root), GITHUB_OUTPUT=str(root / 'output'),
                       LUMYTE_CI_IMAGE='ghcr.io/owner/repo@sha256:' + 'a' * 64)
            subprocess.run(['git', 'init', '-q', str(root)], check=True, env=env)
            unsafe = subprocess.run(['git', 'ls-files'], cwd=root, env=env, text=True, capture_output=True)
            self.assertNotEqual(unsafe.returncode, 0)
            jobs = yaml.safe_load((ROOT / '.github/workflows/documentation-site.yml').read_text())['jobs']
            step = next(s for s in jobs['build']['steps'] if s.get('id') == 'runtime')
            result = subprocess.run(['bash', '-euo', 'pipefail', '-c', step['run']],
                                    cwd=root, env=env, text=True, capture_output=True)
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertIn('key=docs-runtime-v1-', (root / 'output').read_text())
            safe = subprocess.check_output(['git', 'config', '--global', '--get-all', 'safe.directory'], env=env, text=True)
            self.assertEqual([str(root)], safe.splitlines())

    def test_activation_never_seeds_caches_or_overrides_rust_roots(self):
        for mode in ('build', 'test'):
            with self.subTest(mode=mode):
                root, env, result = self.run_initializer('ghcr.io/owner/repo@sha256:' + 'a' * 64, mode)
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertFalse((root / 'seed-probed').exists())
                self.assertFalse((root / 'artifacts/dev-env/nuget-packages/package.marker').exists())
                persisted = (root / 'tmp/lumyte-job-env.sh').read_text() + (root / 'github-env').read_text()
                self.assertNotIn('must-not-be-persisted', persisted)
                env['BASH_ENV'] = str(root / 'tmp/lumyte-job-env.sh')
                probe = subprocess.run(['bash', '-c', 'printf "%s:%s:%s" "$CARGO_HOME" "$RUSTUP_HOME" "$NUGET_PACKAGES"'],
                                       cwd=root, env=env, text=True, capture_output=True)
                self.assertEqual(probe.returncode, 0, probe.stderr)
                self.assertEqual(probe.stdout, str(root / 'workspace-cargo') + ':' + str(root / 'workspace-rustup') + ':' + str(root / 'artifacts/dev-env/nuget-packages'))


if __name__ == '__main__':
    unittest.main()

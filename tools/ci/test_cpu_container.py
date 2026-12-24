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
        (setup / 'environment.sh').write_text('export INITIALIZER_ENVIRONMENT=1\n')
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
        script = yaml.safe_load(ACTION.read_text())['runs']['steps'][0]['run']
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

    def test_native_image_build_does_not_require_optional_gpu_runtime(self):
        root, _, result = self.run_initializer('ghcr.io/owner/repo@sha256:' + 'a' * 64, 'build', gpu_runtime=False)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertTrue((root / 'artifacts/dev-env/nuget-packages/package.marker').exists())
        self.assertFalse((root / 'artifacts/dev-env/dxc').exists())
        self.assertTrue((root / 'seed-probed').exists())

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

    def test_mutable_image_is_rejected(self):
        _, _, result = self.run_initializer('ghcr.io/owner/repo:latest')
        self.assertEqual(result.returncode, 2)
        self.assertIn('immutable image digest', result.stderr)

    def test_producer_seeds_dependencies_but_consumer_does_not(self):
        for mode in ('build', 'test'):
            with self.subTest(mode=mode):
                root, _, result = self.run_initializer('ghcr.io/owner/repo@sha256:' + 'a' * 64, mode)
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertEqual((root / 'artifacts/dev-env/nuget-packages/package.marker').exists(), mode == 'build')
                persisted = (root / 'tmp/lumyte-job-env.sh').read_text() + (root / 'github-env').read_text()
                self.assertNotIn('must-not-be-persisted', persisted)
                self.assertIn('BASH_ENV=', persisted)
                self.assertEqual('LUMYTE_IMAGE_CARGO_CACHE_READY=' in persisted, mode == 'build')

    def test_image_rust_roots_override_workspace_roots_before_seed_and_in_later_shells(self):
        for mode in ('build', 'test'):
            with self.subTest(mode=mode):
                root, env, result = self.run_initializer('ghcr.io/owner/repo@sha256:' + 'a' * 64, mode)
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertEqual((root / 'seed-probed').exists(), mode == 'build')
                persisted = (root / 'github-env').read_text()
                for name, relative in [('CARGO_HOME', 'cargo'), ('RUSTUP_HOME', 'rustup')]:
                    expected = str(root / 'opt/lumyte' / relative)
                    self.assertIn(name + '=' + expected, persisted)
                    env['BASH_ENV'] = str(root / 'tmp/lumyte-job-env.sh')
                    probe = subprocess.run(['bash', '-c', 'printf "%s" "$' + name + '"'],
                                           cwd=root, env=env, text=True, capture_output=True)
                    self.assertEqual(probe.returncode, 0, probe.stderr)
                    self.assertEqual(expected, probe.stdout)

    def test_skipped_chrome_setup_cannot_replace_installed_browser_with_empty_output(self):
        jobs = yaml.safe_load((ROOT / '.github/workflows/composition.yml').read_text())['jobs']
        count = 0
        for key in ('integration-linux-x64', 'browser-fast', 'browser-ui-transitions'):
            for step in jobs[key]['steps']:
                chrome = step.get('env', {}).get('CHROME')
                if chrome is not None:
                    count += 1
                    self.assertIn("|| '/opt/lumyte/chrome/chrome-linux64/chrome'", chrome)
        self.assertGreaterEqual(count, 8)

    def test_aot_producer_and_consumer_share_container_and_package_root_identity(self):
        jobs = yaml.safe_load((ROOT / '.github/workflows/composition.yml').read_text())['jobs']
        producer, consumer = jobs['aot-build'], jobs['aot-all']
        # AOT compiles DXIL shaders; the native profile intentionally omits DXC.
        self.assertEqual(producer['container']['image'], '${{ needs.resolve-ci-images.outputs.browser }}')
        self.assertEqual(producer['container'], consumer['container'])
        self.assertEqual(producer['env']['LUMYTE_CI_IMAGE'], consumer['env']['LUMYTE_CI_IMAGE'])
        for step in producer['steps']:
            command = step.get('run', '')
            if 'source tools/setup/activate.sh' in command:
                # Activation resets NUGET_PACKAGES to the image tool root.
                self.assertIn('source tools/setup/activate.sh\nexport NUGET_PACKAGES="$GITHUB_WORKSPACE/artifacts/dev-env/nuget-packages"', command)
        needs = producer['needs']
        self.assertIn('resolve-ci-images', [needs] if isinstance(needs, str) else needs)
        for job, operation in [(producer, 'create'), (consumer, 'extract')]:
            commands = '\n'.join(step.get('run', '') for step in job['steps'])
            self.assertIn('python3 tools/ci/prebuilt.py ' + operation, commands)
            self.assertNotIn('python tools/ci/prebuilt.py', commands)
            self.assertIn('--nuget-root "$GITHUB_WORKSPACE/artifacts/dev-env/nuget-packages"', commands)

    def test_image_jobs_use_one_container_and_no_nested_docker(self):
        count = 0
        for path in (ROOT / '.github/workflows').glob('*.yml'):
            jobs = yaml.safe_load(path.read_text()).get('jobs', {})
            for name, job in jobs.items():
                if 'LUMYTE_CI_IMAGE' not in job.get('env', {}):
                    continue
                with self.subTest(workflow=path.name, job=name):
                    count += 1
                    self.assertEqual(job['env']['LUMYTE_CI_IMAGE'], job['container']['image'])
                    self.assertEqual('bash', job['defaults']['run']['shell'])
                    self.assertEqual('${{ secrets.GITHUB_TOKEN }}', job['container']['credentials']['password'])
                    initializers = [s for s in job['steps'] if s.get('uses') == './.github/actions/initialize-ci']
                    self.assertEqual(len(initializers), 1)
                    commands = '\n'.join(s.get('run', '') for s in job['steps'])
                    for step in job['steps']:
                        if 'run' in step:
                            syntax = subprocess.run(['bash', '-n'], input=step['run'], text=True, capture_output=True)
                            self.assertEqual(syntax.returncode, 0, str(step.get('name')) + ': ' + syntax.stderr)

                    for forbidden in ('exec-image.sh', 'docker run', 'docker pull', 'docker login', '/var/run/docker.sock'):
                        self.assertNotIn(forbidden, commands)
        self.assertEqual(16, count)
        self.assertFalse((ROOT / 'tools/ci/container/exec-image.sh').exists())
        self.assertFalse((ROOT / 'tools/ci/container/workspace-ownership.sh').exists())

    def test_dependency_smoke_selects_explicit_cpu_project(self):
        import shlex
        source = (ROOT / 'tools/ci/container' / 'smoke-dependencies.sh').read_text()
        commands = [shlex.split(line.strip()) for line in source.splitlines()
                    if line.strip().startswith('dotnet run ')]
        self.assertEqual(len(commands), 1)
        for command in commands:
            separator = command.index('--')
            arguments = command[separator + 1:]
            project = arguments[arguments.index('--project') + 1]
            self.assertEqual(project, 'tests/Core/Lumyte.Memory.Tests/Lumyte.Memory.Tests.csproj')
            self.assertTrue((ROOT / project).is_file())

    def test_dependency_smoke_tests_transferred_project_without_category_publication(self):
        source = (ROOT / 'tools/ci/container' / 'smoke-dependencies.sh').read_text()
        self.assertIn('dotnet test tests/Core/Lumyte.Memory.Tests/Lumyte.Memory.Tests.csproj -c Release --no-build --no-restore', source)
        self.assertNotIn('--target Test ', source)

    def test_offline_browser_smoke_reuses_image_python(self):
        source = (ROOT / 'tools/ci/container' / 'smoke-browser-gpu.sh').read_text()
        self.assertIn('export LUMYTE_PYTHON="$(cat /opt/lumyte/python-path)"', source)
        self.assertIn('export LumyteParleyPythonPath="$LUMYTE_PYTHON"', source)
        self.assertLess(source.index('export LumyteParleyPythonPath='), source.index('dotnet publish '))


if __name__ == '__main__':
    unittest.main()

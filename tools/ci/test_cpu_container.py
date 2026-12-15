"""Run: python3 -m unittest discover -s tools/ci -p test_cpu_container.py."""
import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest

HELPER = Path(__file__).resolve().parent / 'container/exec-cpu.sh'


class CpuContainerTests(unittest.TestCase):
    def run_helper(self, image, build=False):
        with tempfile.TemporaryDirectory() as root:
            base = Path(root)
            docker = base / 'docker'
            docker.write_text('#!/usr/bin/env python3\nimport json,sys\nprint(json.dumps(sys.argv[1:]))\n')
            docker.chmod(0o755)
            env = {**os.environ, 'PATH': str(base) + os.pathsep + os.environ['PATH'],
                   'LUMYTE_CI_IMAGE': image, 'LUMYTE_CI_USE_HOST_SETUP': 'false', 'GITHUB_WORKSPACE': '/producer/repo with spaces',
                   'RUNNER_TEMP': '/producer/temp with spaces', 'GITHUB_RUN_ID': '123',
                   'GITHUB_RUN_ATTEMPT': '2', 'GITHUB_REPOSITORY': 'owner/repository', 'GITHUB_TOKEN': 'not-for-container',
                   'LUMYTE_PREBUILT_CONSUMER': '1'}
            helper = HELPER.with_name('exec-build.sh') if build else HELPER
            return subprocess.run(['bash', str(helper), 'dotnet', '--version'],
                                  env=env, capture_output=True, text=True)

    def test_output_ownership_cleanup_is_wired_before_container_writes(self):
        source = HELPER.with_name('exec-image.sh').read_text()
        self.assertLess(source.index('source tools/ci/container/workspace-ownership.sh'),
                        source.index('source tools/setup/environment.sh'))
        self.assertNotIn('exec "$@"', source[source.index('docker run '):])
        cleanup = HELPER.with_name('workspace-ownership.sh').read_text()
        self.assertIn('trap _lumyte_restore_workspace_owner EXIT', cleanup)
        self.assertIn('--no-dereference', cleanup)
        self.assertIn('-xdev', cleanup)
        self.assertIn('local status=$?', cleanup)

    def test_explicit_host_fallback_preserves_consumer_guard(self):
        with tempfile.TemporaryDirectory() as root:
            work = Path(root)
            setup = work / 'tools/setup'
            setup.mkdir(parents=True)
            (setup / 'activate.sh').write_text('export HOST_FALLBACK_PROBE=host-setup\n')
            env = {**os.environ, 'LUMYTE_CI_USE_HOST_SETUP': 'true', 'LUMYTE_CI_IMAGE': '',
                   'LUMYTE_PREBUILT_CONSUMER': '1'}
            result = subprocess.run(['bash', str(HELPER), 'bash', '-c',
                                     'printf "%s:%s" "$HOST_FALLBACK_PROBE" "$LUMYTE_PREBUILT_CONSUMER"'],
                                    cwd=work, env=env, text=True, capture_output=True)
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertEqual(result.stdout, 'host-setup:1')

    def test_image_test_context_is_explicit_and_keeps_workspace_paths(self):
        source = HELPER.with_name('exec-image.sh').read_text()
        for name in ('PREVIEW_COMMIT', 'PREVIEW_HEAD_COMMIT', 'PREVIEW_LABEL',
                     'LUMYTE_REQUIRE_SOFTWARE_WEBGPU', 'LUMYTE_BROWSER_FLIGHT_RECORDER'):
            self.assertIn(name, source)
        self.assertIn('export MESA_SHADER_CACHE_DIR="$GITHUB_WORKSPACE/artifacts/dev-env/mesa-cache"', source)
        self.assertIn('export NUGET_PACKAGES="$GITHUB_WORKSPACE/artifacts/dev-env/nuget-packages"', source)
        # CHROME belongs to the image; host action outputs must not override it.
        forwarding = source[source.index('for name in'):source.index('docker run ')]
        self.assertNotIn('CHROME', forwarding)
        self.assertNotIn('GHCR_TOKEN', forwarding)

    def test_dependency_smoke_selects_explicit_cpu_project(self):
        import shlex
        source = HELPER.with_name('smoke-dependencies.sh').read_text()
        commands = [shlex.split(line.strip()) for line in source.splitlines()
                    if line.strip().startswith('dotnet run ')]
        self.assertEqual(len(commands), 1)
        for command in commands:
            separator = command.index('--')
            arguments = command[separator + 1:]
            project = arguments[arguments.index('--project') + 1]
            self.assertEqual(project, 'tests/Core/Lumyte.Memory.Tests/Lumyte.Memory.Tests.csproj')
            self.assertTrue((HELPER.parents[3] / project).is_file())

    def test_dependency_smoke_tests_transferred_project_without_category_publication(self):
        source = HELPER.with_name('smoke-dependencies.sh').read_text()
        self.assertIn('dotnet test tests/Core/Lumyte.Memory.Tests/Lumyte.Memory.Tests.csproj -c Release --no-build --no-restore', source)
        self.assertNotIn('--target Test ', source)

    def test_offline_browser_smoke_reuses_image_python(self):
        source = HELPER.with_name('smoke-browser-gpu.sh').read_text()
        self.assertIn('export LUMYTE_PYTHON="$(cat /opt/lumyte/python-path)"', source)
        self.assertIn('export LumyteParleyPythonPath="$LUMYTE_PYTHON"', source)
        self.assertLess(source.index('export LumyteParleyPythonPath='), source.index('dotnet publish '))

    def test_mutable_image_is_rejected(self):
        result = self.run_helper('ghcr.io/owner/repo:latest')
        self.assertEqual(result.returncode, 2)
        self.assertIn('immutable image digest', result.stderr)

    def test_build_wrapper_selects_dependency_seeding_without_tokens(self):
        result = self.run_helper('ghcr.io/owner/repo@sha256:' + 'a' * 64, build=True)
        self.assertEqual(result.returncode, 0, result.stderr)
        args = json.loads(result.stdout)
        self.assertIn('LUMYTE_CONTAINER_MODE=build', args)
        self.assertIn('LUMYTE_CI_IMAGE', args)
        self.assertNotIn('GITHUB_TOKEN', args)
        self.assertEqual(args[-2:], ['dotnet', '--version'])

    def test_mounts_keep_producer_paths_and_no_token_is_forwarded(self):
        result = self.run_helper('ghcr.io/owner/repo@sha256:' + 'a' * 64)
        self.assertEqual(result.returncode, 0, result.stderr)
        args = json.loads(result.stdout)
        self.assertIn('/producer/repo with spaces:/producer/repo with spaces', args)
        self.assertIn('/producer/temp with spaces:/producer/temp with spaces', args)
        self.assertIn('GITHUB_RUN_ID', args)
        self.assertIn('GITHUB_REPOSITORY', args)
        self.assertIn('LUMYTE_PREBUILT_CONSUMER', args)
        self.assertNotIn('GITHUB_TOKEN', args)
        self.assertEqual(args[-2:], ['dotnet', '--version'])
        self.assertNotIn('/var/run/docker.sock:/var/run/docker.sock', args)


if __name__ == '__main__':
    unittest.main()

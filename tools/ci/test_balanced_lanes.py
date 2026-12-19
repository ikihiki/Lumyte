"""Keep grouped smoke tests complete and GPU shards disjoint by construction."""
from pathlib import Path
import os
import shutil
import subprocess
import tempfile
import unittest

import yaml

ROOT = Path(__file__).resolve().parents[2]



class BalancedLaneTests(unittest.TestCase):
    def setUp(self):
        self.jobs = yaml.safe_load((ROOT / '.github/workflows/composition.yml').read_text())['jobs']

    def test_fast_browser_cases_are_grouped_once_and_transitions_remain_independent(self):
        jobs = {key: job for key, job in self.jobs.items() if key.startswith('browser-') and key != 'browser-build'}
        self.assertEqual(set(jobs), {'browser-fast', 'browser-ui-transitions'})
        commands = '\n'.join(step.get('run', '') for job in jobs.values() for step in job['steps'])
        for case in ('Graphics', 'Text', 'UiApplication', 'UiNavigation', 'UiPages', 'UiTransitions', 'Audio'):
            self.assertEqual(commands.count('--target TestBrowser' + case + ' '), 1, case)
        fast = jobs['browser-fast']['steps']
        self.assertEqual(sum('actions/download-artifact@' in step.get('uses', '') for step in fast), 1)

    def test_both_aot_smoke_groups_share_one_setup_and_publication(self):
        consumers = {key: job for key, job in self.jobs.items() if key.startswith('aot-') and key != 'aot-build'}
        self.assertEqual(set(consumers), {'aot-all'})
        steps = consumers['aot-all']['steps']
        commands = '\n'.join(step.get('run', '') for step in steps)
        for group in ('1', '2'):
            self.assertEqual(commands.count('--target TestAotGroup' + group + ' '), 1)
        self.assertEqual(sum('actions/download-artifact@' in step.get('uses', '') for step in steps), 1)

    def test_gpu_backends_each_receive_their_contracts_and_common_cases(self):
        job = self.jobs['gpu-linux-x64']
        self.assertFalse(job['strategy']['fail-fast'])
        self.assertEqual(['Vulkan', 'Wgpu'], job['strategy']['matrix']['backend'])
        self.assertEqual('GpuBackend=${{ matrix.backend }}|GpuContract=Common', job['env']['GPU_TEST_FILTER'])
        commands = '\n'.join(step.get('run', '') for step in job['steps'])
        self.assertIn('\"-p:TestFilter=$GPU_TEST_FILTER\"', commands)
        self.assertIn('\"-p:TestResultsRoot=artifacts/test-results/Gpu/$GPU_TEST_SHARD\"', commands)
        self.assertIn('if [[ "$GPU_TEST_SHARD" == Vulkan ]]', commands)
        self.assertEqual(job['container']['image'], job['env']['LUMYTE_CI_IMAGE'])
        self.assertNotIn('docker run', commands)

    @unittest.skipUnless(shutil.which('dotnet'), 'requires .NET SDK for published runner checks')
    def test_published_runner_selects_or_excludes_assemblies_without_project_sources(self):
        dotnet = str(Path(shutil.which('dotnet')).resolve())
        with tempfile.TemporaryDirectory(prefix='lumyte-shards-') as temporary:
            root = Path(temporary)
            runner = root / '_runner'
            runner.mkdir()
            for name in ('TestGpu.proj', 'TestCategory.targets'):
                shutil.copyfile(ROOT / 'tests/Categories' / name, runner / name)
            projects = ['Lumyte.Graphics.Tests.Gpu', 'Lumyte.Maps.Session.Tests.Gpu', 'Future.Tests.Gpu']
            (root / 'projects.txt').write_text('\n'.join(projects))
            for project in projects:
                (root / project).mkdir()
                (root / project / (project + '.dll')).write_text('fixture only; never loaded')
            fake = root / 'bin'
            fake.mkdir()
            executable = fake / 'dotnet'
            executable.write_text('#!/usr/bin/env bash\nset -euo pipefail\nprintf "%s\\n" "$@" >> "$CALL_LOG"\n')
            executable.chmod(0o755)
            log = root / 'calls.txt'
            env = os.environ.copy()
            env.update(PATH=str(fake) + os.pathsep + env['PATH'], CALL_LOG=str(log))
            for name, exclude, expected in [('Lumyte.Graphics.Tests.Gpu', '', projects[:1]),
                                             ('', 'Lumyte.Graphics.Tests.Gpu', projects[1:])]:
                with self.subTest(project=name, exclude=exclude):
                    log.unlink(missing_ok=True)
                    result = subprocess.run([dotnet, 'msbuild', str(runner / 'TestGpu.proj'), '-target:Test',
                                             '-p:TestProjectName=' + name, '-p:TestProjectExcludeName=' + exclude,
                                             '-p:TestFilter=FullyQualifiedName!=A&FullyQualifiedName!=B'],
                                            cwd=root, env=env, text=True, capture_output=True, timeout=60)
                    self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
                    calls = log.read_text()
                    for project in projects:
                        self.assertEqual(project + '.dll' in calls, project in expected)
                    self.assertIn('--TestCaseFilter:FullyQualifiedName!=A&FullyQualifiedName!=B', calls)


class GpuCachePolicyTests(unittest.TestCase):
    def test_shader_cache_reuses_only_matching_driver_and_backend(self):
        jobs = yaml.safe_load((ROOT / '.github/workflows/composition.yml').read_text())['jobs']
        steps = jobs['gpu-linux-x64']['steps']
        cache = next(step for step in steps if step.get('name') == 'Cache ordinary GPU compiled shaders')['with']
        prefix = cache['restore-keys'].strip()
        self.assertEqual(len(cache['restore-keys'].splitlines()), 1)
        self.assertEqual(cache['key'], prefix + '${{ steps.gpu-cache.outputs.source }}')
        for identity in ('runner.arch', 'steps.gpu-cache.outputs.driver', 'steps.gpu-cache.outputs.packages', 'matrix.backend'):
            self.assertIn('${{ ' + identity + ' }}', prefix)
        self.assertEqual(cache['path'], 'artifacts/dev-env/mesa-cache')
        cold = next(step for step in steps if step.get('name') == 'Native / cold-cache maximum drawing program')
        self.assertEqual(cold['if'], "matrix.backend == 'Vulkan'")
        self.assertIn('mktemp -d', cold['run'])
        self.assertIn('export MESA_SHADER_CACHE_DIR=', cold['run'])
        self.assertLess(steps.index(cold), next(i for i, step in enumerate(steps) if step.get('name') == 'Cache ordinary GPU compiled shaders'))

    def test_ci_cache_experiment_is_local_and_preserves_contracts(self):
        workflow = yaml.safe_load((ROOT / '.github/workflows/composition.yml').read_text())
        steps = workflow['jobs']['gpu-linux-x64']['steps']
        cache = next(s for s in steps if s.get('name') == 'Cache ordinary GPU compiled shaders')
        self.assertEqual(cache['if'], "matrix.backend != 'Wgpu'")
        experiment = next(s for s in steps if s.get('name') == 'Measure Wgpu cold and warm shaders on the same runner')
        self.assertEqual(experiment['if'], "matrix.backend == 'Wgpu'")
        self.assertIn('cold1 warm1 warm2 cold2', experiment['run'])
        self.assertEqual(experiment['run'].count('mktemp -d'), 2)
        self.assertIn('--logger:trx', experiment['run'])
        self.assertIn('lscpu', experiment['run'])


if __name__ == '__main__':
    unittest.main()

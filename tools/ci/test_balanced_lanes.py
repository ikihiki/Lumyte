"""Keep grouped smoke tests complete and GPU shards disjoint by construction."""
from pathlib import Path
import os
import shutil
import subprocess
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[2]



class BalancedLaneTests(unittest.TestCase):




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


if __name__ == '__main__':
    unittest.main()

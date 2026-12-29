"""Exercise category traversal with clean support projects and no solution build."""
import json
import os

from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]


@unittest.skipUnless(shutil.which('dotnet'), 'requires a .NET SDK for the MSBuild traversal test')
class CategoryPublicationTests(unittest.TestCase):
    def test_category_build_is_the_default_target_not_project_collection(self):
        import xml.etree.ElementTree as ET
        for category in ('Cpu', 'Integration', 'Gpu'):
            project = ROOT / 'tests/Categories' / ('Test' + category + '.proj')
            self.assertEqual('Build', ET.parse(project).getroot().attrib['DefaultTargets'])


    def test_cpu_selector_returns_the_same_fake_roots_on_every_host(self):
        with tempfile.TemporaryDirectory(prefix='lumyte-roots-') as temporary:
            root = Path(temporary)
            categories = root / 'tests/Categories'
            categories.mkdir(parents=True)
            for name in ('TestCpu.proj', 'TestCategory.targets'):
                shutil.copyfile(ROOT / 'tests/Categories' / name, categories / name)
            paths = ['tests/Fake/Future.Tests.csproj',
                     'tests/Fake/Lumyte.Platform.Windows.TextInput.Tests.csproj',
                     'tests/Fake/Lumyte.Graphics.Direct3D12.Tests.csproj']
            for name in paths + ['tests/Fake/Abandoned.Tests.csproj']:
                (root / name).parent.mkdir(parents=True, exist_ok=True)
                (root / name).write_text('<Project />')
            (root / 'Lumyte.slnx').write_text('<Solution>' + ''.join(
                '<Project Path="' + name + '" />' for name in paths) + '</Solution>')
            result = subprocess.run(['dotnet', 'msbuild', str(categories / 'TestCpu.proj'),
                                     '-nologo', '-target:CollectProjects', '-getTargetResult:CollectProjects'],
                                    cwd=root, text=True, capture_output=True, timeout=60)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            items = json.loads(result.stdout)['TargetResults']['CollectProjects']['Items']
            self.assertEqual({str(root / name) for name in paths}, {item['Identity'] for item in items})
        source = (ROOT / 'build/Build.Ci.cs').read_text()
        self.assertNotIn('CollectCiTestRoots', source)
        self.assertNotIn('-getTargetResult:', source)
        self.assertNotIn('name.EndsWith(".Tests', source)

    def test_transitive_shared_dependency_builds_once_and_sdk_publish_is_rejected(self):
        with tempfile.TemporaryDirectory(prefix='lumyte-category-sdk-') as temporary:
            root = Path(temporary)
            categories = root / 'tests/Categories'
            categories.mkdir(parents=True)
            for name in ('TestCpu.proj', 'TestCategory.targets'):
                shutil.copyfile(ROOT / 'tests/Categories' / name, categories / name)
            paths = []
            for name in ('Alpha.Tests', 'Beta.Tests', 'Shared'):
                path = root / 'tests' / name / (name + '.csproj')
                path.parent.mkdir(parents=True)
                reference = '<ItemGroup><ProjectReference Include="../Shared/Shared.csproj" /></ItemGroup>' if name != 'Shared' else ''
                marker = '<Target Name="ObserveBuild" AfterTargets="Build"><WriteLinesToFile File="$(MSBuildProjectDirectory)/builds.txt" Lines="built" Overwrite="false" /></Target>' if name == 'Shared' else ''
                path.write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>' + reference + marker + '</Project>')
                inheritance = '' if name == 'Shared' else ' : ProbeShared'
                (path.parent / 'Probe.cs').write_text('public class Probe' + name.replace('.', '') + inheritance + ' {}')
                paths.append(path.relative_to(root).as_posix())
            (root / 'Lumyte.slnx').write_text('<Solution>' + ''.join('<Project Path="' + name + '" />' for name in paths) + '</Solution>')
            result = subprocess.run(['dotnet', 'build', str(categories / 'TestCpu.proj'), '-c', 'Release', '-nologo'],
                                    cwd=root, text=True, capture_output=True, timeout=90)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertEqual(['built'], (root / 'tests/Shared/builds.txt').read_text().splitlines())
            self.assertTrue((root / 'tests/Alpha.Tests/bin/Release/net10.0/Alpha.Tests.dll').exists())
            result = subprocess.run(['dotnet', 'publish', str(categories / 'TestCpu.proj'), '-c', 'Release',
                                     '--no-build', '--no-restore', '-nologo'],
                                    cwd=root, text=True, capture_output=True, timeout=60)
            self.assertNotEqual(result.returncode, 0)
            self.assertIn('deployment requires the cached coordinator', result.stdout + result.stderr)
            self.assertEqual(['built'], (root / 'tests/Shared/builds.txt').read_text().splitlines())
            self.assertFalse((root / 'artifacts/test-publish/Cpu').exists())

    def test_sdk_publish_cannot_restore_or_compile_support_without_coordinator(self):
        with tempfile.TemporaryDirectory(prefix='lumyte-category-') as temporary:
            root = Path(temporary)
            categories = root / 'tests/Categories'
            categories.mkdir(parents=True)
            for name in ('TestIntegration.proj', 'TestCategory.targets'):
                shutil.copyfile(ROOT / 'tests/Categories' / name, categories / name)
            paths = [
                'tests/Fake/Fake.Tests.Integration.csproj',
                'samples/Lumyte.Documentation.Runner/Lumyte.Documentation.Runner.csproj',
                'src/Diagnostics/Lumyte.Diagnostics.Server/Lumyte.Diagnostics.Server.csproj',
                'tests/Audio/Lumyte.Resources.Audio.IntegrationTests/Lumyte.Resources.Audio.IntegrationTests.csproj',
            ]
            # These sentinel targets make forbidden restore/build work observable.
            # SDK Publish must reject before invoking any project or support target.
            project = '''<Project>
  <PropertyGroup>
    <Assets>$(MSBuildProjectDirectory)/obj/project.assets.json</Assets>
    <Compiled>$(MSBuildProjectDirectory)/bin/compiled.marker</Compiled>
  </PropertyGroup>
  <Target Name="Restore">
    <MakeDir Directories="$(MSBuildProjectDirectory)/obj" />
    <WriteLinesToFile File="$(Assets)" Lines="restored" Overwrite="true" />
  </Target>
  <Target Name="Build">
    <Error Condition="!Exists('$(Assets)')" Text="Missing restored support assets" />
    <MakeDir Directories="$(MSBuildProjectDirectory)/bin" />
    <WriteLinesToFile File="$(Compiled)" Lines="compiled" Overwrite="true" />
  </Target>
  <Target Name="Publish">
    <Error Condition="!Exists('$(Assets)')" Text="Missing restored support assets" />
    <Error Condition="!Exists('$(Compiled)')" Text="Missing built support output" />
    <Error Condition="'$(NoBuild)' != 'true'" Text="Publication must consume prebuilt outputs" />
    <MakeDir Directories="$(PublishDir)" />
    <WriteLinesToFile File="$(PublishDir)$(MSBuildProjectName).dll" Lines="published" Overwrite="true" />
  </Target>
</Project>'''
            for relative in paths:
                path = root / relative
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text(project)
            (root / 'Lumyte.slnx').write_text('<Solution><Project Path="' + paths[0] + '" /></Solution>')
            result = subprocess.run(['dotnet', 'publish', str(categories / 'TestIntegration.proj'),
                                     '-c', 'Release', '--no-build', '--no-restore', '-nologo'],
                                    cwd=root, text=True, capture_output=True, timeout=60)
            self.assertNotEqual(result.returncode, 0)
            self.assertIn('deployment requires the cached coordinator', result.stdout + result.stderr)
            for relative in paths:
                self.assertFalse((root / relative).with_name('obj').exists(), relative)
                self.assertFalse((root / relative).with_name('bin').exists(), relative)
            self.assertFalse((root / 'artifacts/test-publish/Integration').exists())


if __name__ == '__main__':
    unittest.main()

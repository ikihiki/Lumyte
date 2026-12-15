"""Exercise category traversal with clean support projects and no solution build."""
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]


@unittest.skipUnless(shutil.which('dotnet'), 'requires a .NET SDK for the MSBuild traversal test')
class CategoryPublicationTests(unittest.TestCase):
    def test_restore_and_build_include_support_before_no_build_publication(self):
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
            # These minimal targets model the assets/build prerequisites without
            # network, real NuGet packages or a native dependency. Missing support
            # traversal is observable before any publication is possible.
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
            for target in ('Restore', 'Build', 'Publish'):
                command = ['dotnet', 'msbuild', str(categories / 'TestIntegration.proj'), '-nologo', '-target:' + target]
                if target == 'Publish':
                    command.append('-p:NoBuild=true')
                result = subprocess.run(command, cwd=root, text=True, capture_output=True, timeout=60)
                self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
                if target == 'Restore':
                    for relative in paths:
                        self.assertTrue((root / relative).with_name('obj').joinpath('project.assets.json').is_file(), relative)
            published = root / 'artifacts/test-publish/Integration'
            self.assertTrue((published / 'Fake.Tests.Integration/Fake.Tests.Integration.dll').is_file())
            for directory, assembly in [('DocumentationRunner', 'Lumyte.Documentation.Runner'),
                                        ('DiagnosticsServer', 'Lumyte.Diagnostics.Server'),
                                        ('Audio', 'Lumyte.Resources.Audio.IntegrationTests')]:
                self.assertTrue((published / '_support' / directory / (assembly + '.dll')).is_file())


if __name__ == '__main__':
    unittest.main()

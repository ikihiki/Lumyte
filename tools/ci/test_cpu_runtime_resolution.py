"""SDK regression: run with dotnet SDK 10.0.403 on PATH."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest
import xml.etree.ElementTree as ET


@unittest.skipUnless(shutil.which('dotnet'), 'dotnet SDK required')
class CpuRuntimeResolutionTests(unittest.TestCase):
    def test_framework_of_one_project_does_not_prune_shared_package(self):
        source = Path(__file__).parent / 'CpuRuntime/CpuRuntime.csproj'
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            project = ET.parse(source)
            project.getroot().find('Import').set('Project', 'projects.props')
            project.write(root / 'Runtime.csproj')
            (root / 'projects.props').write_text(
                '<Project><ItemGroup><ProjectReference Include="web/Web.csproj" />'
                '<PackageReference Include="Microsoft.Extensions.DependencyInjection.Abstractions" '
                'Version="10.0.0" /></ItemGroup></Project>')
            (root / 'web').mkdir()
            (root / 'web/Web.csproj').write_text(
                '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
                '<TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup>'
                '<FrameworkReference Include="Microsoft.AspNetCore.App" />'
                '</ItemGroup></Project>')
            env = {**os.environ, 'DOTNET_CLI_USE_MSBUILD_SERVER': '0'}
            def run(*args):
                result = subprocess.run(['dotnet', *args], cwd=root, env=env,
                                        capture_output=True, text=True, check=True)
                return result.stdout
            run('restore', 'Runtime.csproj', '--ignore-failed-sources')
            def paths(*extra):
                output = run('msbuild', 'Runtime.csproj', '-t:ResolveReferences',
                             '-p:BuildProjectReferences=false', '-m:1', '-nr:false',
                             '-getItem:ReferenceCopyLocalPaths', *extra)
                items = json.loads(output[output.index('{'):])['Items']['ReferenceCopyLocalPaths']
                return {Path(item['Identity']).name for item in items}
            dependency = 'Microsoft.Extensions.DependencyInjection.Abstractions.dll'
            self.assertNotIn(dependency, paths('-p:DisableTransitiveFrameworkReferences=false'))
            self.assertIn(dependency, paths())

    def test_publish_keeps_transitive_content_without_product_builds(self):
        # SDK publish traversal does not propagate ProjectReference.AdditionalProperties.
        # A global --no-build must protect every transitive content evaluation.
        source = Path(__file__).parent / 'CpuRuntime/CpuRuntime.csproj'
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            project = ET.parse(source)
            project.getroot().find('Import').set('Project', 'projects.props')
            project.write(root / 'Runtime.csproj')
            (root / 'projects.props').write_text(
                '<Project><ItemGroup><ProjectReference Include="child/Child.csproj" '
                'AdditionalProperties="NoBuild=true" /></ItemGroup></Project>')
            child = root / 'child'
            child.mkdir()
            (child / 'payload.txt').write_text('required runtime content')
            (child / 'Child.csproj').write_text(
                '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
                '<TargetFramework>net10.0</TargetFramework></PropertyGroup>'
                '<ItemGroup><Content Include="payload.txt" CopyToOutputDirectory="PreserveNewest" '
                'CopyToPublishDirectory="PreserveNewest" /></ItemGroup>'
                '<Target Name="GuardContent" BeforeTargets="AssignTargetPaths" '
                'Condition="&apos;$(GuardProduct)&apos; == &apos;true&apos; and '
                '&apos;$(NoBuild)&apos; != &apos;true&apos;">'
                '<Error Text="Product content attempted compilation" /></Target></Project>')
            leaf = root / 'leaf'
            leaf.mkdir()
            (leaf / 'Leaf.csproj').write_text((child / 'Child.csproj').read_text().replace('payload.txt', 'leaf.txt'))
            (leaf / 'leaf.txt').write_text('transitive content')
            (child / 'Child.csproj').write_text((child / 'Child.csproj').read_text().replace(
                '</Project>', '<ItemGroup><ProjectReference Include="../leaf/Leaf.csproj" /></ItemGroup></Project>'))
            env = {**os.environ, 'DOTNET_CLI_USE_MSBUILD_SERVER': '0'}
            def run(*args):
                return subprocess.run(['dotnet', *args], cwd=root, env=env,
                                      capture_output=True, text=True, check=True)
            run('build', 'child/Child.csproj', '-c', 'Release')
            run('restore', 'Runtime.csproj')
            run('build', 'Runtime.csproj', '-c', 'Release', '--no-restore',
                '-p:GuardProduct=true')
            with self.assertRaises(subprocess.CalledProcessError) as failure:
                run('publish', 'Runtime.csproj', '-c', 'Release', '--no-restore',
                    '-p:GuardProduct=true', '-o', str(root / 'unsafe'))
            self.assertIn('Product content attempted compilation', failure.exception.stdout)
            run('publish', 'Runtime.csproj', '-c', 'Release', '--no-build', '--no-restore',
                '-p:GuardProduct=true', '-o', str(root / 'published'))
            self.assertEqual((root / 'published/payload.txt').read_text(), 'required runtime content')
            self.assertTrue((root / 'published/Child.dll').is_file())
            self.assertEqual((root / 'published/leaf.txt').read_text(), 'transitive content')
            self.assertTrue((root / 'published/Leaf.dll').is_file())

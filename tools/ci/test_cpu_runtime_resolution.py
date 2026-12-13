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

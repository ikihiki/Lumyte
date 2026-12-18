"""Required CI graph: immutable build artifacts feed independent test jobs."""
import re
import subprocess
import unittest
import xml.etree.ElementTree as ET
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parents[2]


class ConsolidationTests(unittest.TestCase):
    def setUp(self):
        self.jobs = yaml.safe_load((ROOT / ".github/workflows/composition.yml").read_text())["jobs"]

    def test_images_resolve_once_and_only_explicit_fallback_installs(self):
        resolver = self.jobs['resolve-ci-images']
        self.assertEqual(resolver['permissions']['packages'], 'read')
        self.assertIn('available', resolver['outputs'])
        for name in ('native-build-linux-x64', 'cpu-linux-x64', 'browser-build'):
            job = self.jobs[name]
            self.assertIn('resolve-ci-images', job['needs'])
            self.assertIn('needs.resolve-ci-images.outputs.', job['env']['LUMYTE_CI_IMAGE'])
            checkout = next(step for step in job['steps'] if 'actions/checkout@' in step.get('uses', ''))
            self.assertIs(checkout['with']['persist-credentials'], False)
            for step in job['steps']:
                if any(tool in step.get('uses', '') for tool in ('setup-dotnet', 'cache-dependencies', 'setup-linux')):
                    self.assertEqual(step['if'], "needs.resolve-ci-images.outputs.available != 'true'")
        publisher = yaml.safe_load((ROOT / '.github/workflows/ci-dependency-image.yml').read_text())
        for job in publisher['jobs'].values():
            check = next(step for step in job['steps'] if step.get('id') == 'published')
            self.assertIn("github.ref == 'refs/heads/main'", check['if'])
            for step in job['steps']:
                if step.get('name', '').startswith('Build '):
                    self.assertEqual(step['if'], "steps.published.outputs.exists != 'true'")

    def test_native_build_once_matching_dependencies(self):
        jobs = self.jobs
        producers = {key for key in jobs if key.startswith("native-build-")}
        self.assertEqual(len(producers), 4)
        consumers = set()
        for key in producers:
            steps = jobs[key]["steps"]
            commands = "\n".join(step.get("run", "") for step in steps)
            self.assertEqual(commands.count("--target Compile") + commands.count("'--target', 'Compile'"), 1)
            self.assertNotIn("--build-lane", commands)
            self.assertNotIn("--lane", commands)
            self.assertIn("--host-only", commands)
            suffix = key.removeprefix("native-build-")
            for lane in ("integration", "cpu", "gpu"):
                consumer = lane + "-" + suffix
                if consumer not in jobs:
                    continue
                consumers.add(consumer)
                self.assertEqual([need for need in jobs[consumer]["needs"] if need not in ("resolve-ci-images", "resolve-arm64-image")], [key])
                self.assertEqual(jobs[consumer]["runs-on"], jobs[key]["runs-on"])
                self.assertEqual(jobs[consumer]["env"]["LUMYTE_PREBUILT_CONSUMER"], "1")
                self.assertEqual(jobs[consumer]["env"]["LUMYTE_PREBUILT_ROOT"], "$" + "{{ github.workspace }}")
        self.assertEqual(len(consumers), 6)
        self.assertIn("cpu-linux-x64", consumers)
        self.assertIn("gpu-linux-x64", consumers)
        self.assertNotIn("cpu-windows-x64", consumers)

    def test_native_common_artifacts_are_removed_and_packaging_is_build_only(self):
        text = (ROOT / '.github/workflows/composition.yml').read_text()
        self.assertNotIn('prebuilt-native-', text)
        self.assertNotIn('native-linux-x64.tar.gz', text)
        for key, job in self.jobs.items():
            commands = '\n'.join(step.get('run', '') for step in job['steps'])
            if key.startswith('integration-'):
                self.assertNotIn('dotnet run --project build', commands)
                self.assertNotIn('prebuilt.py', commands)
                self.assertNotIn("'--target', 'Pack'", commands)
                self.assertIn('/_runner/TestIntegration.proj', commands)
        for key in ('native-build-linux-x64', 'native-build-windows-x64'):
            self.assertTrue(any('NuGet packages' in step.get('name', '') for step in self.jobs[key]['steps']))

    def test_integration_support_publishes_executables_and_compiled_server_deps(self):
        targets = ET.parse(ROOT / 'tests/Categories/TestCategory.targets').getroot()
        support = [group for group in targets.findall('ItemGroup') if "'$(TestCategory)' == 'Integration'" in group.get('Condition', '')]
        self.assertEqual(len(support), 1)
        self.assertEqual({item.findtext('Publication') for item in support[0]}, {'DocumentationRunner', 'DiagnosticsServer', 'Audio'})
        server = ET.parse(ROOT / 'src/Diagnostics/Lumyte.Diagnostics.Server/Lumyte.Diagnostics.Server.csproj').getroot()
        target = next(t for t in server.findall('Target') if t.get('Name') == 'PublishCompiledDependencyManifest')
        self.assertEqual(target.get('AfterTargets'), 'Publish')
        self.assertIn("'$(NoBuild)' == 'true'", target.get('Condition'))
        self.assertEqual(target.find('Copy').get('SourceFiles'), '$(ProjectDepsFilePath)')

    def test_maps_gpu_runs_once_in_the_non_graphics_shard(self):
        job = self.jobs['gpu-linux-x64']
        shards = job['strategy']['matrix']['include']
        other = [row for row in shards if row['project'] == '']
        self.assertEqual(len(other), 1)
        self.assertEqual(other[0]['exclude'], 'Lumyte.Graphics.Tests.Gpu')
        self.assertEqual(other[0]['filter'], '')
        commands = '\n'.join(step.get('run', '') for step in job['steps'])
        self.assertNotIn('TestProjectName=Lumyte.Maps.Session.Tests.Gpu', commands)
        self.assertIn('TestProjectExcludeName=$GPU_TEST_EXCLUDE', commands)

    def test_quality_builds_independently_without_producer_artifacts(self):
        for key in ('quality-linux-x64', 'quality-windows-x64'):
            job = self.jobs[key]
            self.assertFalse(any(need.startswith('native-build-') for need in job.get('needs', [])))
            self.assertNotIn('LUMYTE_PREBUILT_CONSUMER', job.get('env', {}))
            steps = job['steps']
            self.assertFalse(any('actions/download-artifact@' in step.get('uses', '') for step in steps))
            build = next(i for i, step in enumerate(steps) if step.get('name') == 'Build Quality workspace independently')
            quality = next(i for i, step in enumerate(steps) if step.get('name', '').startswith('Quality /'))
            self.assertLess(build, quality)
            self.assertIn('Compile', steps[build]['run'])
            self.assertNotIn('--no-build', steps[build]['run'])
            self.assertNotIn('--no-restore', steps[build]['run'])
            self.assertIn('--no-build', steps[quality]['run'])

    def test_consumers_cannot_rebuild_or_depend_on_output_cache(self):
        for key, job in self.jobs.items():
            if "needs" not in job or key == "package" or not any("actions/download-artifact@" in step.get("uses", "") for step in job["steps"]):
                continue
            steps = job["steps"]
            commands = "\n".join(step.get("run", "") for step in steps)
            self.assertNotIn("--target Compile", commands)
            self.assertNotIn("'--target', 'Compile'", commands)
            self.assertNotRegex(commands, r"dotnet (?:build|restore|publish)")
            self.assertTrue(any("actions/download-artifact@" in step.get("uses", "") for step in steps))
            self.assertFalse(any("setup-linux" in step.get("uses", "") or "cache-native" in step.get("uses", "") for step in steps))
            if key in ("cpu-linux-x64", "gpu-linux-x64") or key.startswith("integration-"):
                self.assertIn("tar -xzf", commands)
                self.assertIn("/_runner/Test", commands)
            else:
                self.assertIn("prebuilt.py extract", commands)
            if key == "cpu-linux-x64":
                self.assertEqual(job["env"]["LUMYTE_CI_IMAGE"], "${{ needs.resolve-ci-images.outputs.native }}")
                fallback = next(step for step in steps if step.get('name') == 'Provision explicit host fallback (no product build)')
                self.assertEqual(fallback['if'], "needs.resolve-ci-images.outputs.available != 'true'")
                self.assertNotIn("apt-get", commands)
            else:
                self.assertIn("LUMYTE_SETUP_TOOLS_ONLY", commands)
            self.assertFalse(any(step.get("continue-on-error") for step in steps))

    def test_browser_aot_and_final_gate(self):
        jobs = self.jobs
        browser = {"graphics", "text", "ui-application", "ui-navigation", "ui-pages", "ui-transitions", "audio"}
        for case in browser:
            job = jobs['browser-ui-transitions' if case == 'ui-transitions' else 'browser-fast']
            self.assertEqual(job["needs"], ["resolve-ci-images", "browser-build"])
            commands = "\n".join(step.get("run", "") for step in job["steps"])
            self.assertIn("--target TestBrowser" + "".join(part.title() for part in case.split("-")) + " ", commands)
            self.assertNotIn("--target TestBrowserContracts", commands)
        job = jobs['aot-all']
        self.assertEqual(job['needs'], ['resolve-ci-images', 'aot-build'])
        for group in ('1', '2'):
            self.assertIn('--target TestAotGroup' + group, str(job))
        expected = {key for key in jobs if key != "package" and any("actions/download-artifact@" in step.get("uses", "") for step in jobs[key]["steps"])}
        self.assertEqual(set(jobs["package"]["needs"]), {k for k in jobs if k.startswith("native-build-")})
        self.assertEqual(set(jobs["ci-success"]["needs"]), expected | {"quality-linux-x64", "quality-windows-x64", "package"})
        self.assertNotIn("if", jobs["package"])
        gpu = jobs["gpu-linux-x64"]["steps"]
        names = [step.get("name") for step in gpu]
        self.assertLess(names.index("Native / cold-cache maximum drawing program"), names.index("Cache ordinary GPU compiled shaders"))
        self.assertIn("-target:ValidatePipeline", str(gpu))

    def test_image_builders_do_not_reinstall_cached_dependencies(self):
        for name in ('native-build-linux-x64', 'browser-build'):
            job = self.jobs[name]
            self.assertEqual(job['env']['LUMYTE_CI_IMAGE'], '${{ needs.resolve-ci-images.outputs.browser }}')
            self.assertEqual(job['permissions']['packages'], 'read')
            commands = '\n'.join(step.get('run', '') for step in job['steps'])
            self.assertIn('dotnet build build', commands)
            if name == 'browser-build':
                self.assertIn('python3 tools/ci/prebuilt.py create', commands)
            else:
                self.assertNotIn('prebuilt.py create', commands)
            for forbidden in ('apt-get', 'mise install', 'setup.sh', 'workload install'):
                self.assertNotIn(forbidden, commands)
            for step in job['steps']:
                if any(name in step.get('uses', '') for name in ('setup-dotnet', 'cache-dependencies', 'setup-linux')):
                    self.assertEqual(step['if'], "needs.resolve-ci-images.outputs.available != 'true'")
        cargo = next(step for step in self.jobs['native-build-linux-x64']['steps'] if step.get('name') == 'Restore native Cargo compilation')
        self.assertNotIn('container-image', cargo.get('with', {}))
        self.assertEqual(self.jobs['native-build-linux-x64']['container']['image'], self.jobs['native-build-linux-x64']['env']['LUMYTE_CI_IMAGE'])
        self.assertEqual(cargo['if'], "env.LUMYTE_IMAGE_CARGO_CACHE_READY != '1'")
        checkpoint = next(step for step in self.jobs['native-build-linux-x64']['steps'] if step.get('name') == 'Checkpoint verified native Cargo compilation')
        self.assertEqual(checkpoint['if'], cargo['if'])

    def test_cpu_image_comparison_is_manual_and_normal_cpu_has_no_legacy_setup(self):
        manual = yaml.safe_load((ROOT / '.github/workflows/ci-cpu-image-comparison.yml').read_text())
        self.assertEqual(set(manual['on']), {'workflow_dispatch'})
        original = manual['jobs']['cpu-linux-x64']
        candidate = manual['jobs']['cpu-container-linux-x64']
        self.assertEqual([need for need in candidate['needs'] if need != 'resolve-ci-images'], original['needs'])
        self.assertEqual(candidate['runs-on'], original['runs-on'])
        for job in (original, candidate, self.jobs['cpu-linux-x64']):
            tests = next(step['run'] for step in job['steps'] if step.get('name') == 'Run CPU tests')
            self.assertIn('artifacts/test-publish/Cpu/_runner/TestCpu.proj -target:Test', tests)
            self.assertNotIn('--filter', tests)
        normal = self.jobs['cpu-linux-x64']
        self.assertNotIn('cpu-container-linux-x64', self.jobs)
        self.assertEqual(normal['container']['image'], normal['env']['LUMYTE_CI_IMAGE'])
        self.assertEqual(normal['permissions']['packages'], 'read')
        commands = '\n'.join(step.get('run', '') for step in normal['steps'])
        self.assertNotIn('docker pull', commands)
        self.assertNotIn('mise install', commands)
        for step in normal['steps']:
            if 'setup-dotnet' in step.get('uses', '') or 'LUMYTE_SETUP_TOOLS_ONLY' in step.get('run', ''):
                self.assertEqual(step['if'], "needs.resolve-ci-images.outputs.available != 'true'")
        self.assertNotIn('cpu-container-linux-x64', self.jobs['package']['needs'])

    def test_retry_uploads_replace_instead_of_merging_attempts(self):
        for job in self.jobs.values():
            for step in job['steps']:
                if 'actions/upload-artifact@' in step.get('uses', ''):
                    self.assertIs(step['with']['overwrite'], True)
        self.assertEqual(self.jobs['package']['steps'][2]['with']['pattern'], 'parley-native-*')

    def test_runtime_validation_follows_tools_only_provisioning(self):
        for key, job in self.jobs.items():
            if 'needs' not in job or key == 'package' or not any('actions/download-artifact@' in step.get('uses', '') for step in job['steps']):
                continue
            commands = '\n'.join(step.get('run', '') for step in job['steps'])
            if key in ('cpu-linux-x64', 'gpu-linux-x64') or key.startswith('integration-'):
                run = next(step for step in job['steps'] if step.get('name') in ('Run CPU tests', 'GPU backend and pixel contracts', 'Run integration tests (Linux)', 'Run integration tests (Windows)'))
                self.assertIn('/_runner/', run['run'])
                self.assertNotIn('dotnet run --project build', run['run'])
                continue
            self.assertIn('--check-runtime', commands)
            marker = 'dpkg-query -W' if key == 'cpu-linux-x64' else 'LUMYTE_SETUP_TOOLS_ONLY'
            self.assertLess(commands.index(marker), commands.index('--check-runtime'))
            extract = next(step['run'] for step in job['steps'] if 'prebuilt.py extract' in step.get('run', ''))
            self.assertIn('--check-runtime', extract)
            self.assertEqual(commands.count('prebuilt.py '), 1)

    def test_streamed_gzip_transport_paths(self):
        for job in self.jobs.values():
            for step in job['steps']:
                if 'prebuilt.py' in step.get('run', ''):
                    self.assertIn('.tar.gz', step['run'])
                if 'actions/upload-artifact@' in step.get('uses', '') and step['with'].get('name', '').startswith('prebuilt-'):
                    self.assertTrue(step['with']['path'].endswith('.tar.gz'))
                    self.assertEqual(step['with']['compression-level'], 0)

    def test_runtime_roles_use_signed_helper_before_reverification(self):
        for key, job in self.jobs.items():
            if 'needs' not in job or key == 'package' or job['runs-on'].startswith('windows') or not any('actions/download-artifact@' in step.get('uses', '') for step in job['steps']):
                continue
            if key == 'cpu-linux-x64':
                commands = '\n'.join(step.get('run', '') for step in job['steps'])
                self.assertIn('dpkg-query -W libopenal1 xvfb xauth', commands)
                fallback = next(step for step in job['steps'] if step.get('name') == 'Provision explicit host fallback (no product build)')
                self.assertEqual(fallback['if'], "needs.resolve-ci-images.outputs.available != 'true'")
                self.assertIn('install-ci-runtime.sh native', fallback['run'])
                self.assertIn('/_runner/TestCpu.proj', commands)
                continue
            step = next(step for step in job['steps'] if step.get('name') == 'Provision tools and runtime only (no product compilation)')
            kind = 'browser' if key.startswith('browser-') else 'aot' if key.startswith('aot-') else 'native'
            self.assertIn('bash tools/setup/install-ci-runtime.sh ' + kind, step['run'])
            if key == 'gpu-linux-x64' or key.startswith('integration-'):
                execution = next(s for s in job['steps'] if s.get('name') in ('GPU backend and pixel contracts', 'Run integration tests (Linux)'))
                self.assertLess(job['steps'].index(step), job['steps'].index(execution))
            else:
                extract = next(s for s in job['steps'] if 'prebuilt.py extract ' in s.get('run', ''))
                self.assertLess(job['steps'].index(step), job['steps'].index(extract))
                self.assertIn('--check-runtime', extract['run'])
            self.assertNotIn('sudo apt-get install', step['run'])

    def test_metadata_analysis_skips_compilers_and_keeps_actual_build_guards(self):
        props = ET.parse(ROOT / 'Directory.Build.props').getroot()
        compile_guard = next(t for t in props.findall('Target') if t.get('Name') == 'RejectPrebuiltProductCompilation')
        self.assertEqual(compile_guard.get('BeforeTargets'), 'CoreCompile')
        self.assertIn("'$(DesignTimeBuild)' != 'true' or '$(SkipCompilerExecution)' != 'true'", compile_guard.get('Condition'))
        preparation = next(t for t in props.findall('Target') if t.get('Name') == 'RejectPrebuiltProductPreparation')
        self.assertIn('Restore', preparation.get('BeforeTargets').split(';'))
        self.assertNotIn('CompileSlangShaders', preparation.get('BeforeTargets').split(';'))
        shader_guard = next(t for t in props.findall('Target') if t.get('Name') == 'RejectPrebuiltShaderCompilation')
        self.assertEqual(shader_guard.get('BeforeTargets'), 'CompileSlangShaders')
        self.assertIn("'$(NoBuild)' != 'true'", shader_guard.get('Condition'))
        self.assertIn("'$(DesignTimeBuild)' != 'true'", shader_guard.get('Condition'))
        self.assertIn("'@(SlangShader)' != ''", shader_guard.get('Condition'))
        self.assertIn('Lumyte.ShaderCompiler', preparation.get('Condition'))
        slang = ET.parse(ROOT / 'tools/shaders/Slang.targets').getroot()
        target = next(t for t in slang.findall('Target') if t.get('Name') == 'CompileSlangShaders')
        self.assertIn("'$(DesignTimeBuild)' != 'true'", target.get('Condition'))
        self.assertIn('LUMYTE_PREBUILT_ROOT', ET.tostring(slang, encoding='unicode'))

    def test_windows_text_input_package_keeps_a_host_appropriate_owner(self):
        step = next(s for s in self.jobs['native-build-windows-x64']['steps'] if s.get('name') == 'Build Windows NuGet packages')
        self.assertIn('src/Platform/Lumyte.Platform.Windows.TextInput', step['run'])
        self.assertIn("'--no-build', '--no-restore'", step['run'])

    def test_bash_syntax(self):
        for job in self.jobs.values():
            for step in job["steps"]:
                if "run" in step and step.get("shell", "bash") == "bash":
                    script = re.sub(r"\$\{\{.*?\}\}", "CI_EXPRESSION", step["run"])
                    subprocess.run(["bash", "-n"], input=script, text=True, check=True)


class ContainerPreparationTests(unittest.TestCase):
    def test_image_consumers_validate_runtime_during_extraction_only(self):
        for workflow in ['composition.yml', 'ci-cpu-image-comparison.yml']:
            jobs = yaml.safe_load((ROOT / '.github/workflows' / workflow).read_text())['jobs']
            for key, job in jobs.items():
                steps = job['steps']
                if not any('prebuilt.py extract ' in step.get('run', '') for step in steps):
                    continue
                transport = [step['run'] for step in steps if 'prebuilt.py ' in step.get('run', '')]
                self.assertEqual(len(transport), 1, (workflow, key))
                self.assertIn('prebuilt.py extract ', transport[0])
                self.assertIn('--check-runtime', transport[0])
                self.assertFalse(any("'tools/ci/prebuilt.py', 'verify'" in step.get('run', '') for step in steps))
                extract = next(step for step in steps if 'prebuilt.py extract ' in step.get('run', ''))
                setup = [step for step in steps if 'LUMYTE_SETUP_TOOLS_ONLY' in step.get('run', '')]
                for step in setup:
                    self.assertLess(steps.index(step), steps.index(extract), (workflow, key))


class ImageConsumerTests(unittest.TestCase):
    def test_all_supported_consumers_use_images_without_duplicate_setup(self):
        jobs = yaml.safe_load((ROOT / '.github/workflows/composition.yml').read_text())['jobs']
        keys = ['integration-linux-x64', 'gpu-linux-x64', 'quality-linux-x64',
                'aot-all']
        keys += [k for k in jobs if k.startswith('browser-') and k != 'browser-build']
        for key in keys:
            job = jobs[key]
            self.assertIn('resolve-ci-images', job['needs'])
            profile = 'native' if key.startswith('aot-') else 'browser'
            self.assertEqual(job['env']['LUMYTE_CI_IMAGE'], '${{ needs.resolve-ci-images.outputs.' + profile + ' }}')
            self.assertEqual(job['permissions']['packages'], 'read')
            for step in job['steps']:
                command = step.get('run', '')
                uses = step.get('uses', '')
                if any(part in uses for part in ('setup-dotnet@', 'setup-chrome@')) or 'LUMYTE_SETUP_TOOLS_ONLY' in command or 'bash tools/setup/setup.sh' in command or 'apt-get' in command:
                    self.assertEqual(step['if'], "needs.resolve-ci-images.outputs.available != 'true'", key)
                elif command and 'docker pull' not in command:
                    self.assertEqual(job['container']['image'], job['env']['LUMYTE_CI_IMAGE'])
                    self.assertNotIn('docker run', command, key)
                    self.assertNotIn('source tools/setup/activate.sh', command, key)
                    self.assertNotIn('install-ci-runtime.sh', command, key)
                if 'actions/checkout@' in uses:
                    self.assertFalse(step['with']['persist-credentials'])
        for key in ['integration-windows-x64', 'quality-windows-x64', 'integration-windows-arm64']:
            self.assertNotIn('LUMYTE_CI_IMAGE', jobs[key].get('env', {}))


class ArmImageTests(unittest.TestCase):
    def test_arm64_publisher_and_consumers_are_native_and_separate(self):
        jobs = yaml.safe_load((ROOT / '.github/workflows/composition.yml').read_text())['jobs']
        resolver = jobs['resolve-arm64-image']
        self.assertEqual(resolver['runs-on'], 'ubuntu-24.04-arm')
        self.assertTrue(any('image-map.py resolve-arm64' in step.get('run', '') for step in resolver['steps']))
        for key in ('native-build-linux-arm64', 'integration-linux-arm64'):
            job = jobs[key]
            self.assertEqual(job['runs-on'], 'ubuntu-24.04-arm')
            self.assertIn('resolve-arm64-image', job['needs'])
            self.assertEqual(job['env']['LUMYTE_CI_IMAGE'], '${{ needs.resolve-arm64-image.outputs.native }}')
            for step in job['steps']:
                if any(name in step.get('uses', '') for name in ('setup-dotnet@', 'setup-linux', 'cache-dependencies')) or 'LUMYTE_SETUP_TOOLS_ONLY' in step.get('run', ''):
                    self.assertEqual(step['if'], "needs.resolve-arm64-image.outputs.available != 'true'")
        workflow = yaml.safe_load((ROOT / '.github/workflows/ci-dependency-image.yml').read_text())
        publisher = workflow['jobs']['native-arm64-dependencies']
        self.assertEqual(publisher['runs-on'], 'ubuntu-24.04-arm')
        commands = '\n'.join(s.get('run', '') for s in publisher['steps'])
        self.assertIn('--profile native-arm64', commands)
        self.assertIn('smoke-precompiled.sh', commands)
        self.assertIn('smoke-dependencies.sh', commands)
        publish = next(s for s in publisher['steps'] if 'image-map.py publish' in s.get('run', ''))
        self.assertIn("github.ref == 'refs/heads/main'", publish['if'])


class PrebuiltCategoryPublishTests(unittest.TestCase):
    def test_no_build_reaches_every_nested_publication(self):
        root = ET.parse(ROOT / 'tests/Categories/TestCategory.targets').getroot()
        properties = root.find('./PropertyGroup/_PrebuiltPublishProperties')
        self.assertIn('$(NoBuild)', properties.attrib['Condition'])
        self.assertIn('NoBuild=true', properties.text)
        self.assertIn('BuildProjectReferences=false', properties.text)
        calls = root.findall('./Target[@Name="Publish"]/MSBuild')
        self.assertEqual(len(calls), 2)
        for call in calls:
            self.assertIn('$(_PrebuiltPublishProperties)', call.attrib['Properties'])
        server = ET.parse(ROOT / 'tests/Diagnostics/Lumyte.Diagnostics.IntegrationTests/Lumyte.Diagnostics.Tests.props').getroot()
        call = server.find('./Target[@Name="PublishDiagnosticServerAssets"]/MSBuild')
        self.assertIn('NoBuild=true', call.attrib['Properties'])
        self.assertIn('NoRestore=true', call.attrib['Properties'])
        self.assertIn('BuildProjectReferences=false', call.attrib['Properties'])


class AuxiliarySplitProjectTests(unittest.TestCase):
    def test_auxiliary_workflows_address_both_split_test_projects(self):
        for workflow, project in (
            ('documentation-site.yml', 'Lumyte.Documentation.Tests'),
            ('component-screening.yml', 'Lumyte.Build.Tests'),
        ):
            with self.subTest(workflow=workflow):
                jobs = yaml.safe_load((ROOT / '.github/workflows' / workflow).read_text())['jobs']
                commands = '\n'.join(step.get('run', '') for job in jobs.values() for step in job.get('steps', []))
                directory = 'tests/Tools/' + project
                self.assertIn('dotnet test ' + directory + '/' + project + '.csproj', commands)
                self.assertIn('dotnet test ' + directory + '/' + project + '.Integration.csproj', commands)
                self.assertNotRegex(commands, r'dotnet\s+test\s+' + re.escape(directory) + r'(?=\s|$)')


class NativeImageRuntimeTests(unittest.TestCase):
    def test_native_image_includes_private_bus_and_exercises_supervisor(self):
        runtime = (ROOT / 'tools/setup/install-ci-runtime.sh').read_text()
        native = next(line for line in runtime.splitlines() if 'native) packages=' in line)
        self.assertIn('dbus-daemon', native)
        self.assertIn('libglib2.0-bin', native)
        smoke = (ROOT / 'tools/ci/container/smoke-precompiled.sh').read_text()
        self.assertIn('command -v dbus-daemon', smoke)
        self.assertIn('command -v gdbus', smoke)
        self.assertIn('cargo +1.99.1 test --locked --offline --release', smoke)
        self.assertIn('src/UI/Lumyte.UI.WebView.Cef.Supervisor/Cargo.toml', smoke)
        self.assertIn('--test-threads=1', smoke)


if __name__ == "__main__":
    unittest.main()

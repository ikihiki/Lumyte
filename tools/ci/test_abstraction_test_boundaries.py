"""Classify tests by actual backend connections, not managed threads or fake hosts."""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]


class AbstractionTestBoundaryTests(unittest.TestCase):
    def test_managed_core_contracts_have_no_empty_integration_lane(self):
        for area in ('Core/Lumyte.Memory.Tests', 'Core/Lumyte.Signals.Tests',
                     'Core/Lumyte.Execution.Tests', 'Core/Lumyte.Mathematics.Tests',
                     'Animation/Lumyte.Animation.Tests'):
            folder = ROOT / 'tests' / area
            self.assertFalse((folder / (folder.name + '.Integration.csproj')).exists())
            self.assertTrue(any((folder / 'Cpu/Abstraction').glob('*.cs')))

    def test_resource_connections_keep_real_sources_in_integration(self):
        folder = ROOT / 'tests/Core/Lumyte.Resources.Tests'
        self.assertEqual({'EmbeddedResourceSourceTests.cs', 'FileResourceChangeSourceTests.cs',
                          'ResourceSourceStreamingTests.cs'},
                         {path.name for path in (folder / 'Integration').glob('*.cs')})
        for path in (folder / 'Cpu/Abstraction').glob('*.cs'):
            for forbidden in ('File.WriteAll', 'File.ReadAll', 'Directory.CreateDirectory',
                              'Process.Start(', 'new FileSystemWatcher('):
                self.assertNotIn(forbidden, path.read_text(), str(path))

    def test_graphics_resource_recovery_uses_a_fake_device_in_cpu(self):
        folder = ROOT / 'tests/Graphics/Lumyte.Resources.Graphics.Tests'
        self.assertFalse((folder / 'Lumyte.Resources.Graphics.Tests.Integration.csproj').exists())
        self.assertIn('TestDevice device', (folder / 'Cpu/Abstraction/ResourceImageEffectTests.cs').read_text())
        self.assertIn('class TestDevice', (folder / 'Shared/TestDevice.cs').read_text())
        for lane in ('Shared', 'Cpu'):
            for path in (folder / lane).rglob('*.cs'):
                self.assertNotIn('new SlangShaderCompiler(', path.read_text(), str(path))
                self.assertNotIn('WgpuDevice.Create(', path.read_text(), str(path))

    def test_fake_http_client_is_cpu_but_real_encoder_remains_integration(self):
        folder = ROOT / 'tests/Diagnostics/Lumyte.Diagnostics.UI.Automation.Tests'
        self.assertEqual({'VideoEncodingTests.cs'},
                         {path.name for path in (folder / 'Integration').glob('*.cs')})
        handler = (folder / 'Shared/LoopbackHandler.cs').read_text()
        self.assertIn('LoopbackHandler : HttpMessageHandler', handler)
        self.assertIn('override async Task<HttpResponseMessage> SendAsync', handler)
        self.assertNotIn('new SocketsHttpHandler', handler)
        self.assertTrue((folder / 'Cpu/Abstraction/ClientTests.cs').exists())

    def test_diagnostics_web_assets_are_published_for_cpu_and_integration(self):
        path = ROOT / 'tests/Diagnostics/Lumyte.Diagnostics.IntegrationTests/Lumyte.Diagnostics.Tests.props'
        target = next(item for item in ET.parse(path).iter('Target')
                      if item.attrib.get('Name') == 'PublishDiagnosticServerAssets')
        self.assertNotIn('Condition', target.attrib)
        self.assertEqual('Publish', target.attrib['AfterTargets'])

    def test_fake_d3d12_cpu_is_not_filtered_out_of_linux_build(self):
        source = (ROOT / 'build/Build.Ci.cs').read_text()
        host_filter = source.split('private static bool IsHostProject(string path)', 1)[1]
        self.assertNotIn('"Lumyte.Graphics.Direct3D12.Tests"', host_filter)
        self.assertIn('"Lumyte.Graphics.Direct3D12"', host_filter)
        self.assertNotIn('"Lumyte.Platform.Windows.TextInput.Tests"', host_filter)
        self.assertIn('"Lumyte.Platform.Windows.TextInput"', host_filter)

    def test_fake_d3d12_does_not_run_slang_in_cpu(self):
        folder = ROOT / 'tests/Graphics/Lumyte.Graphics.Direct3D12.Tests'
        project = ET.parse(folder / 'Lumyte.Graphics.Direct3D12.Tests.csproj')
        self.assertEqual('Cpu', next(project.iter('LumyteTestCategory')).text)
        for lane in ('Shared', 'Cpu'):
            for path in (folder / lane).rglob('*.cs'):
                self.assertNotIn('new SlangShaderCompiler(', path.read_text(), str(path))
        self.assertIn('new FakeQueueDriver()',
                      (folder / 'Cpu/Abstraction/PartialSubmissionTests.cs').read_text())
        self.assertIn('new SlangShaderCompiler()',
                      (folder / 'Integration/ShaderTargetTests.cs').read_text())

    def test_cpu_audio_never_selects_a_native_workload_by_environment(self):
        folder = ROOT / 'tests/Audio/Lumyte.Audio.Benchmark.Tests'
        source = (folder / 'Cpu/Abstraction/BackendAndExecutionTests.cs').read_text()
        self.assertIn('new CpuExecutionBenchmarks()', source)
        self.assertNotIn('NativeExecutionBenchmarks', source)
        self.assertNotIn('LUMYTE_BENCHMARK_EXECUTION_NATIVE', source)
        self.assertIn('new NativeExecutionBenchmarks()',
                      (folder / 'Integration/BackendAndExecutionTests.cs').read_text())

    def test_generated_managed_examples_are_cpu(self):
        for rel in ('ui/headless.md', 'ui/layout.md', 'ui/navigation.md', 'ui/pages.md',
                    'ui/transitions.md', 'ui/webview.md', 'signals/async.md',
                    'diagnostics/README.md'):
            text = (ROOT / 'docs/features' / rel).read_text()
            self.assertIn('lane=cpu', text, rel)
            self.assertNotIn('lane=integration', text, rel)

    def test_reclassified_entry_points_remain_in_the_solution(self):
        solution = (ROOT / 'Lumyte.slnx').read_text()
        for area, name in (
            ('Graphics/Lumyte.Graphics.Direct3D12.Tests', 'Lumyte.Graphics.Direct3D12.Tests'),
            ('UI/Lumyte.UI.PublicApi.Tests', 'Lumyte.UI.PublicApi.Tests'),
            ('UI/Lumyte.UI.IntegrationTests', 'Lumyte.UI.EndToEnd.Tests'),
            ('Diagnostics/Lumyte.Diagnostics.IntegrationTests', 'Lumyte.Diagnostics.EndToEnd.Tests'),
            ('Platform/Lumyte.Platform.Windows.TextInput.Tests', 'Lumyte.Platform.Windows.TextInput.Tests'),
            ('Maps/Lumyte.Maps.UI.Tests', 'Lumyte.Maps.UI.Host.Tests'),
        ):
            path = ROOT / 'tests' / area / (name + '.csproj')
            self.assertTrue(path.exists())
            self.assertIn(path.relative_to(ROOT).as_posix(), solution)
            self.assertEqual('Cpu', next(ET.parse(path).iter('LumyteTestCategory')).text)


if __name__ == '__main__':
    unittest.main()

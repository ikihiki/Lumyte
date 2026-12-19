"""Contract checks for the three x64 software GPU lanes."""
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[2]


class GpuLaneTests(unittest.TestCase):
    def test_three_software_backends_are_required(self):
        workflow = (ROOT / '.github/workflows/composition.yml').read_text()
        self.assertIn('backend: [Vulkan, Wgpu]', workflow)
        self.assertIn('name: Gpu (win-x64, Direct3D12 WARP)', workflow)
        success = workflow.split('  ci-success:', 1)[1]
        self.assertIn('- gpu-linux-x64', success)
        self.assertIn('- gpu-windows-x64', success)

    def test_arm64_and_integration_do_not_publish_gpu_artifacts(self):
        workflow = (ROOT / '.github/workflows/composition.yml').read_text()
        for block in re.split(r'(?=^  [a-z][a-z0-9-]+:\n)', workflow, flags=re.M):
            if block.startswith(('  native-build-linux-arm64:', '  native-build-windows-arm64:', '  integration-windows-')):
                self.assertNotIn('tests-Gpu-', block)

    def test_common_gpu_methods_have_explicit_backend(self):
        for path in (ROOT / 'tests/Graphics/Lumyte.Graphics.Tests/Gpu').glob('*.cs'):
            source = path.read_text()
            gpu = re.findall(r'\[(?:GpuFact|GpuTheory|IntegrationGpuFact)[^\]]*\]', source)
            traits = re.findall(r'\[Trait\("(?:GpuBackend|GpuContract)", "(?:Vulkan|Wgpu|Common)"\)\]', source)
            with self.subTest(file=path.name):
                self.assertEqual(len(gpu), len(traits))

    def test_common_contracts_run_in_all_three_lanes(self):
        workflow = (ROOT / '.github/workflows/composition.yml').read_text()
        self.assertIn('GpuBackend=${{ matrix.backend }}|GpuContract=Common', workflow)
        self.assertIn("'-p:TestFilter=GpuContract=Common'", workflow)
        self.assertIn('LUMYTE_GPU_BACKEND: Direct3D12', workflow)
        common = list((ROOT / 'tests/Graphics/Lumyte.Graphics.Tests/Gpu').glob('*.cs'))
        self.assertEqual(51, sum(p.read_text().count('[Trait("GpuContract", "Common")]') for p in common))

    def test_gpu_consumers_never_build_or_publish(self):
        workflow = (ROOT / '.github/workflows/composition.yml').read_text()
        blocks = {b.split(':', 1)[0].strip(): b for b in
                  re.split(r'(?=^  [a-z][a-z0-9-]+:\n)', workflow, flags=re.M)}
        for name, producer in (('gpu-linux-x64', 'native-build-linux-x64'),
                               ('gpu-windows-x64', 'native-build-windows-x64')):
            with self.subTest(job=name):
                consumer = blocks[name]
                self.assertIn(producer, consumer)
                self.assertIn('actions/download-artifact@', consumer)
                self.assertIn('digest-mismatch: error', consumer)
                self.assertIn("LUMYTE_PREBUILT_CONSUMER: '1'", consumer)
                self.assertNotIn('exec-image.sh build', consumer)
                self.assertNotRegex(consumer, r"dotnet (?:build|restore|publish|run)\b")
                self.assertNotIn("'publish',", consumer)
                self.assertNotIn("'build',", consumer)

    def test_gpu_producers_publish_but_do_not_run_contracts(self):
        workflow = (ROOT / '.github/workflows/composition.yml').read_text()
        blocks = {b.split(':', 1)[0].strip(): b for b in
                  re.split(r'(?=^  [a-z][a-z0-9-]+:\n)', workflow, flags=re.M)}
        for name in ('native-build-linux-x64', 'native-build-windows-x64'):
            with self.subTest(job=name):
                producer = blocks[name]
                self.assertIn('actions/upload-artifact@', producer)
                self.assertIn('.sha256', producer)
                self.assertIn('TestGpu.proj', producer)
                self.assertNotIn('-target:Test', producer)
                self.assertNotIn('-target:ValidatePipeline', producer)

    def test_rid_producers_publish_category_reference_graphs(self):
        workflow = (ROOT / '.github/workflows/composition.yml').read_text()
        self.assertNotIn('gpu-build-linux-x64:', workflow)
        self.assertNotIn('gpu-build-windows-x64:', workflow)
        self.assertIn('dotnet publish tests/Categories/TestGpu.proj -c Release --no-build --no-restore -p:GpuBackend=Linux', workflow)
        self.assertIn("'tests/Categories/TestGpu.proj', '-c', 'Release', '--no-build', '--no-restore', '-p:GpuBackend=Direct3D12'", workflow)
        self.assertIn('name: gpu-published-linux-x64\n', workflow)

    def test_vulkan_theories_keep_backend_coverage(self):
        for name, attribute in (
            ('tests/Graphics/Lumyte.Graphics.Drawing.Tests/Gpu/DescriptorReuseGpuTests.cs', 'DrawingGpuTheory'),
        ):
            source = (ROOT / name).read_text()
            self.assertIn('[Trait("GpuBackend", "Vulkan")]\n    [' + attribute + ']', source)

    def test_upper_drawing_contracts_run_without_gpu_gates(self):
        root = ROOT / 'tests'
        self.assertFalse((root / 'Graphics/Lumyte.Graphics.Svg.Tests/Lumyte.Graphics.Svg.Tests.Gpu.csproj').exists())
        self.assertTrue((root / 'Graphics/Lumyte.Graphics.Svg.Tests/Lumyte.Graphics.Svg.Tests.csproj').exists())
        self.assertFalse((root / 'UI/Lumyte.UI.Application.Tests/Lumyte.UI.Application.Tests.Gpu.csproj').exists())
        blend = (root / 'Maps/Lumyte.Maps.Tests/Cpu/LayerBlendDrawingTests.cs').read_text()
        self.assertEqual(34, blend.count('[InlineData('))
        self.assertIn('[Theory]', blend)
        self.assertIn('new Fake2D()', blend)
        self.assertNotIn('MapGpuTheory', blend)
        svg = (root / 'Graphics/Lumyte.Graphics.Svg.Tests/Lumyte.Graphics.Svg.Tests.props').read_text()
        self.assertNotIn('Lumyte.Graphics.Wgpu', svg)
        self.assertFalse((root / 'Maps/Lumyte.Maps.Tests/Lumyte.Maps.Tests.Gpu.csproj').exists())
        self.assertTrue((root / 'Graphics/Lumyte.Graphics.Drawing.Conformance.Tests/Lumyte.Graphics.Drawing.Conformance.Tests.Gpu.csproj').exists())
        self.assertFalse((root / 'UI/Lumyte.UI.Benchmark.Tests/Lumyte.UI.Benchmark.Tests.Gpu.csproj').exists())
        self.assertTrue((root / 'Graphics/Lumyte.Graphics.Presentation.Benchmark.Tests/Lumyte.Graphics.Presentation.Benchmark.Tests.Gpu.csproj').exists())

    def test_chart_navigation_pixel_equivalence_is_preserved_in_graphics(self):
        source = (ROOT / 'tests/Graphics/Lumyte.Graphics.Hosting.Tests/Gpu/UiHostedChartRenderingTests.cs').read_text()
        self.assertIn('frame < 16', source)
        self.assertIn('new ChartNavigation()', source)
        self.assertIn('UiPointerDevice.Touch', source)
        self.assertIn('Assert.Equal(expected, actual)', source)

    def test_fake2d_is_a_shared_backend_neutral_project(self):
        project = 'tests/Lumyte.Tests.Fake2D/Lumyte.Tests.Fake2D.csproj'
        source = (ROOT / project).read_text()
        self.assertEqual(1, source.count('<ProjectReference '))
        self.assertIn('Lumyte.Graphics.Drawing2D.csproj', source)
        self.assertIn('<IsTestProject>false</IsTestProject>', source)
        self.assertIn(project, (ROOT / 'Lumyte.slnx').read_text())
        self.assertFalse((ROOT / 'tests/Shared/Fake2D.cs').exists())
        for name in ('Maps/Lumyte.Maps.Tests/Lumyte.Maps.Tests.props',
                     'Graphics/Lumyte.Graphics.Svg.Tests/Lumyte.Graphics.Svg.Tests.props',
                     'UI/Lumyte.UI.Application.Tests/Lumyte.UI.Application.Tests.props'):
            with self.subTest(project=name):
                props = (ROOT / 'tests' / name).read_text()
                self.assertIn('Lumyte.Tests.Fake2D.csproj', props)
                self.assertNotIn('Shared/Fake2D.cs', props)

    def test_ui_cpu_project_does_not_reference_backends_or_sample_hosts(self):
        props = (ROOT / 'tests/UI/Lumyte.UI.Application.Tests/Lumyte.UI.Application.Tests.props').read_text()
        self.assertIn('docs/features/ui/capture-diagnostics.md', props)
        self.assertIn('Documentation.Declarations.targets', props)
        for name in ('Lumyte.Graphics.Pipelines.csproj', 'Lumyte.Graphics.Wgpu.csproj',
                     'Lumyte.Documentation.Runner.csproj'):
            self.assertNotIn(name, props)

    def test_warp_requires_pinned_release_and_software_selection(self):
        self.assertIn('Include="Microsoft.Direct3D.WARP" Version="1.0.23"',
                      (ROOT / 'Directory.Packages.props').read_text())
        for name in ('DescriptorPageTests.cs', 'GpuTimingTests.cs', 'ArgumentTableLifetimeTests.cs',
                     'PipelineKeyTests.cs', 'ResourceValidationCacheTests.cs'):
            source = (ROOT / 'tests/Graphics/Lumyte.Graphics.Direct3D12.Tests/Gpu' / name).read_text()
            self.assertNotIn('new() { EnableDebugLayer = true }', source)
            self.assertNotIn('Direct3D12Device.Create();', source)
            self.assertIn('UseWarp = true', source)
        native = (ROOT / 'build/Targets/Direct3D12Native.targets').read_text()
        self.assertIn('Link="WARP/d3d10warp.dll"', native)
        self.assertNotIn('d3d10warp.pdb', native)
        workflow = (ROOT / '.github/workflows/composition.yml').read_text()
        self.assertIn("LUMYTE_REQUIRE_REDISTRIBUTABLE_WARP: '1'", workflow)

    def test_local_common_gpu_runner_retains_default_backend(self):
        source = (ROOT / 'tests/Graphics/Lumyte.Graphics.Tests/Shared/GpuContractDevice.cs').read_text()
        self.assertIn('OperatingSystem.IsWindows() ? "Direct3D12" : "Vulkan"', source)

    def test_windows_adapter_path_cannot_swallow_filter_arguments(self):
        runner = (ROOT / 'tests/Categories/TestCategory.targets').read_text()
        self.assertIn('--TestAdapterPath:%(_PublishedTest.RootDir)%(_PublishedTest.Directory).&quot;', runner)
        self.assertNotIn('--TestAdapterPath:%(_PublishedTest.RootDir)%(_PublishedTest.Directory)&quot;', runner)

    def test_common_root_adapter_supports_direct3d_without_owning_borrowed_tables(self):
        source = (ROOT / 'tests/Graphics/Lumyte.Graphics.Tests/Shared/ShaderCopyHotPathTests.cs').read_text()
        self.assertIn('ShaderTarget.Dxil => "Direct3D12"', source)
        self.assertIn('OpCodes.Castclass, device.GetType()', source)
        self.assertNotIn('typeof(VulkanDevice)', source)
        self.assertIn('borrowed source table', source)

    def test_gpu_roots_exclude_hardware_benchmark_suites(self):
        source = (ROOT / 'tests/Categories/TestCategory.targets').read_text()
        selected = source.split('<!-- GPU producers', 1)[1].split('<Target Name="CollectProjects">', 1)[0]
        self.assertNotIn('Lumyte.UI.Benchmark.Tests', selected)
        self.assertNotIn('Lumyte.Graphics.Benchmark.Tests', selected)


if __name__ == '__main__':
    unittest.main()

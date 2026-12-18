"""Keep UI CPU test inputs separate from optional host integration dependencies."""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
UI = ROOT / 'tests/UI'


class UiTestBoundaryTests(unittest.TestCase):
    def test_heavy_direct_references_are_integration_only(self):
        forbidden = ('Drawing2D.RenderGraph',
                     'Graphics.Text.Parley', 'UI.TextEditing.Parley', 'Documentation.Runner')
        for path in UI.rglob('*.props'):
            for item in ET.parse(path).iter('ProjectReference'):
                target = item.attrib['Include']
                if any(name + '/' in target for name in forbidden):
                    if path.parent.name == "Lumyte.UI.IntegrationTests" and "Drawing2D.RenderGraph" in target:
                        continue  # Managed graph adapter subject, not a hardware backend.
                    expected = "'$(LumyteTestCategory)' == 'Integration'"
                    if path.parent.name == 'Lumyte.UI.TextEditing.Tests':
                        expected += " or '$(LumyteTestCategory)' == 'Gpu'"
                    self.assertEqual(expected, item.attrib.get('Condition'), str(path) + ': ' + target)

    def test_cpu_inputs_do_not_use_graph(self):
        for folder in UI.iterdir():
            for lane in ('Cpu', 'Shared'):
                for path in (folder / lane).rglob('*.cs'):
                    text = path.read_text()
                    if folder.name != 'Lumyte.UI.IntegrationTests':
                        self.assertNotIn('using Lumyte.Graphics.Drawing2D.RenderGraph;', text, str(path))

    def test_headless_driver_is_managed_and_hardware_free(self):
        folder = ROOT / 'src/UI/Lumyte.UI.Application.Headless'
        refs = [item.attrib['Include'] for item in ET.parse(folder / 'Lumyte.UI.Application.Headless.csproj').iter('ProjectReference')]
        self.assertEqual(['../Lumyte.UI.Application/Lumyte.UI.Application.csproj'], refs)
        source = (folder / 'HeadlessDriver.cs').read_text()
        for forbidden in ('CreateDevice(', 'CreateWindow(', 'DllImport', 'LibraryImport', 'Wgpu', 'RenderGraph'):
            self.assertNotIn(forbidden, source)

    def test_fake_text_connections_do_not_construct_parley(self):
        folder = UI / 'Lumyte.UI.TextEditing.Tests'
        source = (folder / 'Shared/Abstraction/ConnectionTests.cs').read_text()
        self.assertIn('Provider = layoutProvider ?? new LayoutProvider();', source)
        self.assertIn('ITextInputService', source)
        self.assertNotIn('Parley', source)
        self.assertNotIn('File.OpenRead', source)
        self.assertTrue((folder / 'Cpu/Abstraction/ConnectionTests.cs').exists())
        self.assertFalse((folder / 'Integration/ConnectionTests.cs').exists())

    def test_application_has_only_three_happy_path_smokes(self):
        folder = UI / 'Lumyte.UI.Application.Tests/Integration'
        cases = [path for path in folder.rglob('*.cs') if '[Fact]' in path.read_text() or '[Theory]' in path.read_text()]
        self.assertEqual({'AnimationHostTests.cs', 'RecordingHostTests.cs'}, {path.name for path in cases})
        self.assertEqual(3, sum(path.read_text().count('[Fact]') for path in cases))

    def test_managed_sample_adapter_has_no_runner_or_native_driver(self):
        folder = UI / 'Lumyte.UI.IntegrationTests'
        project = ET.parse(folder / 'Lumyte.UI.EndToEnd.Tests.csproj')
        self.assertEqual('Cpu', next(project.iter('LumyteTestCategory')).text)
        props = (folder / 'Lumyte.UI.Tests.props').read_text()
        self.assertNotIn('Documentation.Runner', props)
        self.assertIn('Documentation.Declarations.targets', props)
        for path in (folder / 'Cpu').glob('*.cs'):
            for forbidden in ('Wgpu', 'Parley', 'LibraryImport', 'DllImport', 'CreateNative'):
                self.assertNotIn(forbidden, path.read_text(), str(path))
        self.assertIn('new DispatchDevice()', (folder / 'Cpu/GraphFrameTests.cs').read_text())
        self.assertIn('TestPlatform Platform', (folder / 'Cpu/HostRoutingTests.cs').read_text())

    def test_recording_device_is_the_abstraction_only_fake(self):
        for path in UI.rglob('*.props'):
            self.assertNotIn('Lumyte.Graphics.BenchmarkDevice.csproj', path.read_text())
        props = (UI / 'Lumyte.UI.Application.Tests/Lumyte.UI.Application.Tests.props').read_text()
        self.assertIn('Lumyte.Tests.Fake3D.csproj', props)
        for name in ('PresenterProfilingTests.cs', 'RetainedFrameLifetimeTests.cs'):
            source = (UI / 'Lumyte.UI.Application.Tests/Cpu' / name).read_text()
            self.assertIn('new Fake3D(', source)

    def test_charts_observe_drawing_without_friend_access(self):
        drawing = (ROOT / 'src/Graphics/Lumyte.Graphics.Drawing2D/Lumyte.Graphics.Drawing2D.csproj').read_text()
        self.assertNotIn('InternalsVisibleTo Include="Lumyte.UI.Charts.Tests"', drawing)
        folder = UI / 'Lumyte.UI.Charts.Tests'
        self.assertIn('Lumyte.Tests.Fake2D.csproj', (folder / 'Lumyte.UI.Charts.Tests.csproj').read_text())
        for path in (folder / 'Cpu').glob('*.cs'):
            for internal_api in ('.Commands', 'IDrawingSceneSource2D', 'DrawingSceneEntry2D'):
                self.assertNotIn(internal_api, path.read_text(), str(path))

    def test_image_layer_composition_uses_direct_drawing(self):
        folder = ROOT / 'src/UI/Lumyte.UI.Application'
        source = (folder / 'UiImageLayerRenderer.cs').read_text()
        self.assertIn('DirectDrawingImageCompositor2D', source)
        for forbidden in ('GraphicsPipelineSession', 'DrawingPipelineBuilder2D',
                          'DrawingPipelineResources2D', 'Drawing2D.RenderGraph', 'Graphics.Pipelines'):
            self.assertNotIn(forbidden, source)
        refs = [item.attrib['Include'] for item in ET.parse(folder / 'Lumyte.UI.Application.csproj').iter('ProjectReference')]
        self.assertFalse(any('Drawing2D.RenderGraph' in target for target in refs))
        for path in folder.glob('*.cs'):
            self.assertNotIn('using Lumyte.Graphics.Pipelines;', path.read_text(), str(path))

    def test_real_text_video_is_separate_from_fake_transport(self):
        folder = UI / 'Lumyte.UI.TextEditing.Tests'
        gpu = ET.parse(folder / 'Lumyte.UI.TextEditing.Tests.Gpu.csproj')
        self.assertEqual('Gpu', next(gpu.iter('LumyteTestCategory')).text)
        self.assertIn('Lumyte.UI.TextEditing.Tests.Gpu.csproj', (ROOT / 'Lumyte.slnx').read_text())
        native = (folder / 'Gpu/VideoExecutionTests.cs').read_text()
        self.assertIn('ParleyTextEngine2D()', native)
        self.assertIn('VulkanDevice.Create()', native)
        shared = (folder / 'Shared/Abstraction/EditingExecutionHandler.cs').read_text()
        self.assertNotIn('Vulkan', shared)
        self.assertNotIn('Parley', shared)
        self.assertIn('HttpMessageHandler', shared)
        self.assertTrue((folder / 'Cpu/Abstraction/DiagnosticExecutionTests.cs').exists())

    def test_webview_helper_is_staged_only_for_integration(self):
        path = UI / 'Lumyte.UI.WebView.Tests/Lumyte.UI.WebView.Tests.props'
        target = next(item for item in ET.parse(path).iter('Target')
                      if item.attrib.get('Name') == 'StagePublishedHelper')
        self.assertEqual("'$(LumyteTestCategory)' == 'Integration'", target.attrib['Condition'])


if __name__ == '__main__':
    unittest.main()

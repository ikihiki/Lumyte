"""Keep UI CPU test inputs separate from optional host integration dependencies."""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
UI = ROOT / 'tests/UI'


class UiTestBoundaryTests(unittest.TestCase):
    def test_heavy_direct_references_are_integration_only(self):
        forbidden = ('Application.Headless', 'Drawing2D.RenderGraph',
                     'Graphics.Text.Parley', 'UI.TextEditing.Parley', 'Documentation.Runner')
        for path in UI.rglob('*.props'):
            for item in ET.parse(path).iter('ProjectReference'):
                target = item.attrib['Include']
                if any(name + '/' in target for name in forbidden):
                    self.assertEqual("'$(LumyteTestCategory)' == 'Integration'",
                                     item.attrib.get('Condition'), str(path) + ': ' + target)

    def test_cpu_inputs_do_not_use_headless_or_graph(self):
        for folder in UI.iterdir():
            for lane in ('Cpu', 'Shared'):
                for path in (folder / lane).rglob('*.cs'):
                    text = path.read_text()
                    self.assertNotIn('using Lumyte.UI.Application.Headless;', text, str(path))
                    self.assertNotIn('using Lumyte.Graphics.Drawing2D.RenderGraph;', text, str(path))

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
            self.assertNotIn('.Commands', path.read_text(), str(path))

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

    def test_webview_helper_is_staged_only_for_integration(self):
        path = UI / 'Lumyte.UI.WebView.Tests/Lumyte.UI.WebView.Tests.props'
        target = next(item for item in ET.parse(path).iter('Target')
                      if item.attrib.get('Name') == 'StagePublishedHelper')
        self.assertEqual("'$(LumyteTestCategory)' == 'Integration'", target.attrib['Condition'])


if __name__ == '__main__':
    unittest.main()

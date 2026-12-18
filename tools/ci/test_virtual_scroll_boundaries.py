"""Production virtual drawing boundaries must not pull in graph execution."""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]


class VirtualDrawingBoundaryTests(unittest.TestCase):
    def test_maps_ui_production_closure_is_graph_free(self):
        seen = set()

        def visit(path):
            path = path.resolve()
            if path in seen:
                return
            self.assertTrue(path.is_file(), str(path))
            seen.add(path)
            for item in ET.parse(path).iter('ProjectReference'):
                target = item.attrib['Include']
                if '$' not in target:
                    visit(path.parent / target)

        visit(ROOT / 'src/Maps/Lumyte.Maps.UI/Lumyte.Maps.UI.csproj')
        names = {path.stem for path in seen}
        self.assertIn('Lumyte.Graphics.Drawing2D', names)
        self.assertFalse(names & {'Lumyte.Graphics.Drawing2D.RenderGraph',
                                  'Lumyte.Graphics.RenderGraph',
                                  'Lumyte.Graphics.Pipelines',
                                  'Lumyte.Graphics.Hosting',
                                  'Lumyte.Pipelines',
                                  'Lumyte.Documentation.Runner',
                                  'Lumyte.Graphics.Wgpu',
                                  'Lumyte.Graphics.Vulkan'})

    def test_map_options_do_not_expose_pipeline_implementation(self):
        text = (ROOT / 'src/Maps/Lumyte.Maps.UI/MapTileLayerOptions.cs').read_text()
        self.assertNotIn('DrawingPipelineBuilder2D', text)
        self.assertNotIn('RenderGraph', text)
        self.assertIn('DrawingRetentionOptions2D', text)

    def test_dependency_guard_runs_in_cpu_ci(self):
        text = (ROOT / '.github/workflows/composition.yml').read_text()
        self.assertIn('python3 -m unittest tools/ci/test_virtual_scroll_boundaries.py', text)

    def test_merged_maps_cpu_tests_are_graph_free(self):
        seen = set()

        def visit(path):
            path = path.resolve()
            if path in seen:
                return
            seen.add(path)
            tree = ET.parse(path)
            for item in tree.iter('Import'):
                target = item.attrib.get('Project', '')
                if target and '$' not in target:
                    visit(path.parent / target)
            for item in tree.iter('ProjectReference'):
                target = item.attrib['Include']
                if '$' in target:
                    self.assertEqual('$(_LumyteShaderToolProject)', target)
                    continue
                visit(path.parent / target)

        visit(ROOT / 'tests/Maps/Lumyte.Maps.Tests/Lumyte.Maps.Tests.csproj')
        names = {path.stem for path in seen}
        self.assertNotIn('Lumyte.Graphics.Drawing2D.RenderGraph', names)
        self.assertNotIn('Lumyte.Graphics.RenderGraph', names)
        self.assertNotIn('Lumyte.Graphics.Pipelines', names)
        self.assertNotIn('Lumyte.Pipelines', names)
        self.assertIn('Lumyte.Tests.Fake2D', names)
        self.assertIn('Lumyte.Tests.Fake3D', names)
        self.assertNotIn('Lumyte.Graphics.BenchmarkDevice', names)
        self.assertNotIn('Lumyte.Graphics.Hosting', names)
        self.assertFalse((ROOT / 'tests/Maps/Lumyte.Maps.Session.Tests/Lumyte.Maps.Session.Tests.csproj').exists())

    def test_fake3d_references_only_abstractions(self):
        path = ROOT / 'tests/Lumyte.Tests.Fake3D/Lumyte.Tests.Fake3D.csproj'
        refs = [item.attrib['Include'] for item in ET.parse(path).iter('ProjectReference')]
        self.assertEqual(['../../src/Graphics/Lumyte.Graphics.Abstractions/Lumyte.Graphics.Abstractions.csproj'], refs)
        drawing = (ROOT / 'src/Graphics/Lumyte.Graphics.Drawing2D/Lumyte.Graphics.Drawing2D.csproj').read_text()
        self.assertNotIn('InternalsVisibleTo Include="Lumyte.Maps.Tests"', drawing)
        self.assertTrue((ROOT / 'tests/Graphics/Lumyte.Graphics.Drawing2D.Tests/Cpu/ScanlineCoveragePlanTests.cs').exists())

    def test_maps_ui_cpu_does_not_pull_in_application_host(self):
        seen = set()

        def visit(path):
            path = path.resolve()
            if path in seen:
                return
            seen.add(path)
            tree = ET.parse(path)
            for item in tree.iter('Import'):
                target = item.attrib.get('Project', '')
                if target and '$' not in target:
                    visit(path.parent / target)
            for item in tree.iter('ProjectReference'):
                target = item.attrib['Include']
                if '$' in target:
                    self.assertEqual('$(_LumyteShaderToolProject)', target)
                    continue
                visit(path.parent / target)

        visit(ROOT / 'tests/Maps/Lumyte.Maps.UI.Tests/Lumyte.Maps.UI.Tests.csproj')
        names = {path.stem for path in seen}
        for forbidden in ('Lumyte.UI.Application.Headless', 'Lumyte.UI.Application',
                          'Lumyte.Graphics.Drawing2D.RenderGraph', 'Lumyte.Graphics.RenderGraph',
                          'Lumyte.Graphics.Pipelines', 'Lumyte.Pipelines', 'Lumyte.Graphics.Hosting'):
            self.assertNotIn(forbidden, names)
        folder = ROOT / 'tests/Maps/Lumyte.Maps.UI.Tests'
        self.assertFalse((folder / 'Shared/ApplicationRetirementTests.cs').exists())
        self.assertTrue((folder / 'Host/ApplicationRetirementTests.Fixtures.cs').exists())
        integration = ET.parse(folder / 'Lumyte.Maps.UI.Host.Tests.csproj')
        self.assertEqual('Cpu', next(integration.iter('LumyteTestCategory')).text)
        self.assertTrue(any('Lumyte.UI.Application.Headless.csproj' in item.attrib['Include']
                            for item in integration.iter('ProjectReference')))

    def test_fake2d_self_tests_are_independent_of_svg(self):
        folder = ROOT / 'tests/Lumyte.Tests.Fake2D.Tests'
        refs = [item.attrib['Include'] for item in ET.parse(folder / 'Lumyte.Tests.Fake2D.Tests.csproj').iter('ProjectReference')]
        self.assertEqual(['../Lumyte.Tests.Fake2D/Lumyte.Tests.Fake2D.csproj'], refs)
        self.assertFalse((ROOT / 'tests/Graphics/Lumyte.Graphics.Svg.Tests/Fake2DTests.cs').exists())
        source = (folder / 'Fake2DTests.cs').read_text()
        self.assertEqual(5, source.count('[InlineData('))
        self.assertIn('ComplexClipsAreRejectedInsteadOfApproximated', source)
        self.assertNotIn('SvgDocument2D', source)
        svg = (ROOT / 'tests/Graphics/Lumyte.Graphics.Svg.Tests/SvgDrawingTests.cs').read_text()
        self.assertIn('.ObservedCommands()', svg)
        self.assertNotIn('.Commands', svg)
        drawing = (ROOT / 'src/Graphics/Lumyte.Graphics.Drawing2D/Lumyte.Graphics.Drawing2D.csproj').read_text()
        self.assertNotIn('InternalsVisibleTo Include="Lumyte.Graphics.Svg.Tests"', drawing)

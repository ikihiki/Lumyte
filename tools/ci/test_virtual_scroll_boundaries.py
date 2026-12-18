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

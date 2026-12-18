"""Keep fake acquisition independent of native input and migrated cases in CPU."""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
MOVED = ('OrderedInputTests', 'OrderedClockTests', 'OrderedVirtualizationTests',
         'WindowActionTests', 'WindowInspectionTests')


class FakeInputBoundaryTests(unittest.TestCase):
    def test_fake_references_only_input_abstractions(self):
        path = ROOT / 'tests/Lumyte.Tests.FakeInput/Lumyte.Tests.FakeInput.csproj'
        refs = [item.attrib['Include'] for item in ET.parse(path).iter('ProjectReference')]
        self.assertEqual(['../../src/Input/Lumyte.Input.Abstractions/Lumyte.Input.Abstractions.csproj'], refs)
        source = (path.parent / 'FakeInput.cs').read_text()
        for forbidden in ('Lumyte.Platform', 'Lumyte.Windowing', 'Lumyte.UI', 'Lumyte.Graphics'):
            self.assertNotIn(forbidden, source)

    def test_input_contracts_are_cpu_not_ui_end_to_end(self):
        cpu = ROOT / 'tests/Input/Lumyte.Input.Advanced.Tests/Cpu'
        integration = ROOT / 'tests/UI/Lumyte.UI.IntegrationTests'
        for name in MOVED:
            source = (cpu / (name + '.cs')).read_text()
            self.assertIn('new FakeInput(', source)
            self.assertNotIn('OrderedFixture', source)
            self.assertNotIn('"Execution", "Integration"', source)
            self.assertFalse((integration / (name + '.cs')).exists())
        props = (cpu.parent / 'Lumyte.Input.Advanced.Tests.props').read_text()
        self.assertIn('Lumyte.Tests.FakeInput.csproj', props)
        self.assertNotIn('Documentation.Runner', props)
        self.assertNotIn('UI.Application', props)

    def test_migrated_input_cpu_closure_has_no_ui_or_graph(self):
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
                self.assertNotIn('$', target)
                visit(path.parent / target)

        visit(ROOT / 'tests/Input/Lumyte.Input.Advanced.Tests/Lumyte.Input.Advanced.Tests.csproj')
        for path in seen:
            self.assertFalse(path.stem.startswith(('Lumyte.UI.', 'Lumyte.Graphics.',
                                                  'Lumyte.Platform.', 'Lumyte.Windowing',
                                                  'Lumyte.Documentation.Runner')), str(path))

    def test_window_mapping_stays_outside_the_common_fake(self):
        adapter = (ROOT / 'tests/UI/Lumyte.UI.IntegrationTests/OrderedFixture.cs').read_text()
        self.assertIn('IWindowInputSource', adapter)
        self.assertIn('FakeInput _input', adapter)
        self.assertNotIn('Queue<InputEventBatch>', adapter)
        self.assertNotIn('class Device', adapter)

    def test_actual_acquisition_buffer_is_a_cpu_subject_not_a_fake(self):
        folder = ROOT / 'tests/Platform/Lumyte.Platform.Input.Tests'
        project = ET.parse(folder / 'Lumyte.Platform.Input.Tests.csproj')
        self.assertEqual('Cpu', next(project.iter('LumyteTestCategory')).text)
        refs = [item.attrib['Include'] for item in project.iter('ProjectReference')]
        self.assertEqual(['../../../src/Input/Lumyte.Input/Lumyte.Input.csproj',
                          '../../../src/Platform/Lumyte.Platform.Abstractions/Lumyte.Platform.Abstractions.csproj'], refs)
        compiled = [item.attrib['Include'] for item in project.iter('Compile')]
        self.assertIn('../../../src/Platform/Shared/BufferedInputSource.cs', compiled)
        source = (folder / 'Cpu/BufferedAcquisitionTests.cs').read_text()
        self.assertIn('new BufferedInputSource(', source)
        self.assertNotIn('new FakeInput(', source)
        self.assertFalse((ROOT / 'tests/UI/Lumyte.UI.IntegrationTests/BufferedAcquisitionTests.cs').exists())
        self.assertIn('tests/Platform/Lumyte.Platform.Input.Tests/Lumyte.Platform.Input.Tests.csproj',
                      (ROOT / 'Lumyte.slnx').read_text())

    def test_fake_and_its_contract_tests_are_registered(self):
        solution = (ROOT / 'Lumyte.slnx').read_text()
        for name in ('Lumyte.Tests.FakeInput', 'Lumyte.Tests.FakeInput.Tests'):
            self.assertIn('tests/' + name + '/' + name + '.csproj', solution)
        project = ROOT / 'tests/Lumyte.Tests.FakeInput.Tests/Lumyte.Tests.FakeInput.Tests.csproj'
        self.assertEqual('Cpu', next(ET.parse(project).iter('LumyteTestCategory')).text)


if __name__ == '__main__':
    unittest.main()

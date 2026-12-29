"""Exercise discovered-class assignment, including theory rows and malformed catalogs."""
import importlib.util
from pathlib import Path
import unittest

spec = importlib.util.spec_from_file_location('engine_shards', Path(__file__).with_name('shard-engine-integration.py'))
shards = importlib.util.module_from_spec(spec)
spec.loader.exec_module(shards)


class EngineIntegrationShardTests(unittest.TestCase):
    def test_every_discovered_class_is_assigned_once_and_theories_stay_together(self):
        names = [f'    Lumyte.Build.IntegrationTests.C{i}.Check(value: {row})' for i in range(12) for row in range(i + 1)]
        output = 'A total of 1 test files matched\nThe following Tests are available:\n' + '\n'.join(names)
        result = shards.partition(output, 4)
        flat = [name for group in result for name in group]
        self.assertEqual(len(flat), 12)
        self.assertEqual(len(set(flat)), 12)
        self.assertEqual(set(flat), {f'Lumyte.Build.IntegrationTests.C{i}' for i in range(12)})
        self.assertTrue(all(result))
        self.assertEqual(result, shards.partition('The following Tests are available:\n' + '\n'.join(reversed(names)), 4))

    def test_unknown_or_empty_catalogs_fail_closed(self):
        for output in ['', 'No tests available', 'The following Tests are available:\n    Unsupported custom display name']:
            with self.subTest(output=output), self.assertRaises(ValueError):
                shards.partition(output, 4)
        with self.assertRaises(ValueError):
            shards.partition('    Lumyte.Build.IntegrationTests.A.Check', 0)

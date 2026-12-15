"""Published sample scenarios must retain coverage without project execution."""
import importlib.util
from pathlib import Path
import unittest
from unittest.mock import patch

SPEC = importlib.util.spec_from_file_location('published_samples', Path(__file__).with_name('run_published_samples.py'))
MODULE = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(MODULE)


class PublishedSamplesTests(unittest.TestCase):
    def test_keeps_all_45_distribution_scenarios(self):
        scenarios = list(MODULE.scenarios(Path('/tmp/input.json'), Path('/tmp/font.ttf')))
        self.assertEqual(len(scenarios), 45)
        self.assertEqual(sum(openal for _, _, openal in scenarios), 9)
        self.assertEqual(sum(program == 'Audio' for program, _, _ in scenarios), 22)
        for _, arguments, _ in scenarios:
            self.assertNotIn('--project', arguments)
            self.assertNotIn('--no-build', arguments)
        self.assertIn(('DocumentationRunner', ['--id', 'features/input/README.md#workflow', '/tmp/input.json'], False), scenarios)
        self.assertIn(('DocumentationRunner', ['--id', 'features/ui/collections.md#workflow', '/tmp/font.ttf'], False), scenarios)

    def test_missing_publication_fails_without_build_fallback(self):
        with patch('sys.argv', ['runner', '--published-root', '/no-such-lumyte-publication']):
            with patch.object(MODULE.subprocess, 'run') as run:
                with self.assertRaises(FileNotFoundError):
                    MODULE.main()
                run.assert_not_called()


if __name__ == '__main__':
    unittest.main()

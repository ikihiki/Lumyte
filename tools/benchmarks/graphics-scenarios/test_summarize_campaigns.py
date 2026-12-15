import contextlib
import importlib.util
import io
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import extension_pairs as e

SPEC = importlib.util.spec_from_file_location('inventory', Path(__file__).with_name('summarize-campaigns.py'))
INVENTORY = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(INVENTORY)


class InventoryTests(unittest.TestCase):
    def fixture(self, path, duration=11000, frames=2000, qualified=True, aa=False, pairs=5):
        e.dump(path / 'plan.json', dict(paths={'A': 'canvas', 'B': 'canvas' if aa else 'scene'},
               profile={'update': 'one'}, aaNoiseControl=aa, warmup=200, pairs=pairs))
        sample = dict(elapsedMs=duration, frames=frames, stageDistributions={'hostFrameMs': {'medianMs': 1}})
        pairs = [dict(pair=i + 1, order=['A', 'B'] if i % 2 == 0 else ['B', 'A'], summaries={'A': sample, 'B': sample}) for i in range(pairs)]
        e.dump(path / 'comparison.json', dict(status='measured' if qualified else 'unstable-or-duration-shortfall',
               minimumDurationMet=duration >= 10000, processPairs=pairs, medianHostRatioBoverA=1,
               medianThroughputRatioBoverA=1, scope='original scope retained'))
        pilot = path / 'pilot-A'
        pilot.mkdir()
        e.dump(pilot / 'manifest.json', {'sourceCommit': 'frozen-source'})

    def test_archive_bytes_and_aa_identity_are_recomputed(self):
        with tempfile.TemporaryDirectory() as temporary:
            path = Path(temporary)
            self.fixture(path, aa=True)
            e.archive(path)
            data = INVENTORY.campaign(path)
            self.assertEqual(data['kind'], 'A/A noise control')
            self.assertTrue(data['qualified'])
            self.assertEqual(data['formalProcessCount'], 10)
            self.assertEqual(data['archive']['compressedBytes'], (path / 'evidence.tar.gz').stat().st_size)
            self.assertEqual(data['archive']['sha256'], INVENTORY.digest(path / 'evidence.tar.gz'))
            self.assertEqual(data['archive']['uncompressedMemberBytes'], sum(data['archive']['rawFileBytes'].values()))

    def test_false_duration_and_frame_qualification_rejected(self):
        for duration, frames, expected in [(9999, 2000, 'duration'), (11000, 1999, 'budget')]:
            with tempfile.TemporaryDirectory() as temporary:
                path = Path(temporary)
                self.fixture(path, duration, frames)
                with self.assertRaisesRegex(ValueError, expected):
                    INVENTORY.campaign(path)

    def test_shortfall_remains_visible_without_archive(self):
        with tempfile.TemporaryDirectory() as temporary:
            path = Path(temporary)
            self.fixture(path, duration=7000, qualified=False)
            data = INVENTORY.campaign(path)
            self.assertFalse(data['qualified'])
            self.assertFalse(data['minimumDurationMet'])
            self.assertIsNone(data['archive'])

    def extension_fixture(self, path, qualified=True, with_scope=False):
        # Match extension_pairs.campaign output, including a legacy comparison
        # lacking scope; no fabricated core-only paths/summaries/manifest.
        commands = [dict(label='pilot-' + side, phase='pilot', frames=200, warmup=0) for side in ('A', 'B')]
        processes = []
        if qualified:
            for pair in range(5):
                for side in e.order(pair):
                    label = f'pair-{pair + 1}-{side}'
                    commands.append(dict(label=label, phase='formal', frames=2000, warmup=200))
                    processes.append(dict(label=label, groups={'effect': dict(elapsedMs=11000)}))
        e.dump(path / 'plan.json', dict(schema=e.SCHEMA, family='Effects', profile='opaque-1080p',
               method='vector', depth=1, pairs=5, aaNoiseControl=True, warmup=200, commands=commands))
        comparison = dict(status='measured' if qualified else 'pilot-only', minimumDurationMet=qualified,
                          processPairs=[{'effect': 1} for _ in range(5)] if qualified else [],
                          processPairDispersion={})
        if with_scope:
            comparison['scope'] = 'explicit producer extension scope'
        e.dump(path / 'comparison.json', comparison)
        if processes:
            e.dump(path / 'processes.json', processes)
        (path / 'pilot-A').mkdir()
        e.dump(path / 'pilot-A/provenance-before.json', {'commit': 'extension-source'})
        if qualified:
            e.archive(path)

    def test_extension_shaped_comparisons_without_scope_are_inventoried(self):
        for qualified in (True, False):
            with self.subTest(qualified=qualified), tempfile.TemporaryDirectory() as temporary:
                path = Path(temporary)
                self.extension_fixture(path, qualified=qualified)
                data = INVENTORY.campaign(path)
                self.assertEqual(data['qualified'], qualified)
                self.assertEqual(data['sourceCommit'], 'extension-source')
                self.assertIn('Effects extension', data['scopeNote'])
                self.assertIn('A/A noise control', data['scopeNote'])
                self.assertEqual(data['formalProcessCount'], 10 if qualified else 0)

    def test_explicit_extension_scope_is_preserved(self):
        with tempfile.TemporaryDirectory() as temporary:
            path = Path(temporary)
            self.extension_fixture(path, with_scope=True)
            self.assertEqual(INVENTORY.campaign(path)['scopeNote'], 'explicit producer extension scope')

    def test_core_accepts_more_than_five_declared_pairs(self):
        with tempfile.TemporaryDirectory() as temporary:
            path = Path(temporary)
            self.fixture(path, pairs=6)
            e.archive(path)
            data = INVENTORY.campaign(path)
            self.assertTrue(data['qualified'])
            self.assertEqual(data['formalProcessCount'], 12)

    def test_core_still_rejects_small_incomplete_or_malformed_pairs(self):
        for case in ('four', 'incomplete', 'missing-side', 'duplicate-pair'):
            with self.subTest(case=case), tempfile.TemporaryDirectory() as temporary:
                path = Path(temporary)
                self.fixture(path, pairs=4 if case == 'four' else 5)
                plan = e.read(path / 'plan.json')
                comparison = e.read(path / 'comparison.json')
                if case == 'incomplete':
                    plan['pairs'] = 6
                elif case == 'missing-side':
                    del comparison['processPairs'][0]['summaries']['B']
                elif case == 'duplicate-pair':
                    comparison['processPairs'][1]['pair'] = 1
                e.dump(path / 'plan.json', plan)
                e.dump(path / 'comparison.json', comparison)
                with self.assertRaises(ValueError):
                    INVENTORY.campaign(path)

    def test_discovery_uses_comparison_artifacts_with_mixed_directory_names(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            names = ['formal-core', 'text-aa', 'effects-pilot', 'local-one-depth1']
            for name in names:
                path = root / name
                path.mkdir()
                if name == 'effects-pilot':
                    self.extension_fixture(path, qualified=False)
                else:
                    self.fixture(path, qualified=False, duration=7000)
            (root / 'incomplete').mkdir()
            e.dump(root / 'incomplete/plan.json', {})
            output = root / 'inventory.json'
            with patch('sys.argv', ['inventory', '--root', str(root), '--output', str(output)]), contextlib.redirect_stdout(io.StringIO()):
                INVENTORY.main()
            data = json.loads(output.read_text())
            self.assertEqual({Path(row['path']).name for row in data['campaigns']}, set(names))

    def test_discovery_without_any_formal_prefix(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            path = root / 'effects-pilot'
            path.mkdir()
            self.extension_fixture(path, qualified=False)
            output = root / 'inventory.json'
            with patch('sys.argv', ['inventory', '--root', str(root), '--output', str(output)]), contextlib.redirect_stdout(io.StringIO()):
                INVENTORY.main()
            self.assertEqual(len(json.loads(output.read_text())['campaigns']), 1)


if __name__ == '__main__':
    unittest.main()

"""Deterministic standard Cargo cache safety and no-recompile proof tests."""
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch


def module(name):
    path = Path(__file__).parent / 'container' / (name + '.py')
    spec = importlib.util.spec_from_file_location(name, path)
    result = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(result)
    return result


p = module('cargo-prebuilt')
recipe = module('precompile-cargo')


class CargoPrebuiltTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.base = Path(self.temp.name)
        self.root = self.base / 'producer'
        self.dest = self.base / 'consumer'
        self.cache = self.base / 'cache'
        self.root.mkdir()
        self.dest.mkdir()
        self.patch = patch.object(p, 'identity', return_value={'sdk': 'same'})
        self.patch.start()
        self.addCleanup(self.patch.stop)
        for name in p.TARGETS:
            target = self.root / name / 'release/deps/dependency.rlib'
            target.parent.mkdir(parents=True)
            target.write_bytes(b'compiled dependency')

    def test_native_roundtrip_preserves_mtime_and_omits_wasm(self):
        p.create(self.root, self.cache, 'native')
        p.seed(self.dest, self.cache)
        for name in p.TARGETS[:3]:
            a = self.root / name / 'release/deps/dependency.rlib'
            b = self.dest / name / 'release/deps/dependency.rlib'
            self.assertEqual(a.read_bytes(), b.read_bytes())
            self.assertEqual(a.stat().st_mtime_ns, b.stat().st_mtime_ns)
        self.assertFalse((self.dest / p.TARGETS[3]).exists())
        p.seed(self.dest, self.cache)

    def test_wasm_layer_contains_no_duplicate_native_cache(self):
        p.create(self.root, self.cache, 'browser')
        manifest = json.loads((self.cache / 'manifest.json').read_text())
        self.assertTrue(all(name.startswith(p.TARGETS[3] + '/') for name in manifest['entries']))
        p.seed(self.dest, self.cache)

    def test_corrupt_cache_fails_before_any_output(self):
        p.create(self.root, self.cache, 'native')
        manifest = json.loads((self.cache / 'manifest.json').read_text())
        (self.cache / sorted(manifest['entries'])[-1]).write_bytes(b'corrupt')
        with self.assertRaisesRegex(ValueError, 'Changed precompiled'):
            p.seed(self.dest, self.cache)
        self.assertEqual(list(self.dest.iterdir()), [])

    def test_changed_toolchain_does_not_seed_stale_outputs(self):
        p.create(self.root, self.cache, 'native')
        with patch.object(p, 'identity', return_value={'sdk': 'changed'}):
            with self.assertRaises(p.Incompatible):
                p.seed(self.dest, self.cache)
        self.assertEqual(list(self.dest.iterdir()), [])

    def test_no_overwrite_and_no_symlink_escape(self):
        p.create(self.root, self.cache, 'native')
        dest = self.dest / p.TARGETS[0] / 'release/deps/dependency.rlib'
        dest.parent.mkdir(parents=True)
        dest.write_bytes(b'PR build output')
        with self.assertRaisesRegex(ValueError, 'Refusing to overwrite'):
            p.seed(self.dest, self.cache)
        dest.unlink()
        outside = self.base / 'outside'
        outside.write_bytes(b'compiled dependency')
        dest.symlink_to(outside)
        with self.assertRaisesRegex(ValueError, 'Symlink'):
            p.seed(self.dest, self.cache)

    def test_dependency_and_std_recompilation_fail_the_warm_probe(self):
        recipe.assert_dependencies_fresh('Compiling lumyte_text_parley v0.1.0\nFinished release')
        for name in ('std', 'core', 'parley', 'wgpu-core'):
            with self.subTest(name=name), self.assertRaises(ValueError):
                recipe.assert_dependencies_fresh('\x1b[32mCompiling\x1b[0m ' + name + ' v1.0\nFinished release')
        with self.assertRaisesRegex(ValueError, 'Missing Cargo completion'):
            recipe.assert_dependencies_fresh('')


if __name__ == '__main__':
    unittest.main()

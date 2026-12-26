"""Content-addressed artifact transfer safety and no-recompile proof tests."""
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
        self.files = []
        for number in range(2):
            target = self.root / p.CACHE_ENTRIES / (str(number) * 64) / 'payload/tool'
            target.parent.mkdir(parents=True)
            target.write_bytes(('compiled artifact ' + str(number)).encode())
            target.chmod(0o755)
            self.files.append(target.relative_to(self.root))
        receipt = self.root / 'artifacts/build/cache/receipts/local.json'
        receipt.parent.mkdir(parents=True)
        receipt.write_text('local execution receipt')

    def test_common_entries_roundtrip_preserves_mtime_mode_and_omits_receipts(self):
        p.create(self.root, self.cache, 'native')
        p.seed(self.dest, self.cache)
        for name in self.files:
            a, b = self.root / name, self.dest / name
            self.assertEqual(a.read_bytes(), b.read_bytes())
            self.assertEqual(a.stat().st_mtime_ns, b.stat().st_mtime_ns)
            self.assertEqual(b.stat().st_mode & 0o777, 0o755)
        self.assertFalse((self.dest / 'artifacts/build/cache/receipts').exists())
        p.seed(self.dest, self.cache)

    def test_browser_uses_same_entry_namespace_without_project_roots(self):
        p.create(self.root, self.cache, 'browser')
        manifest = json.loads((self.cache / 'manifest.json').read_text())
        self.assertEqual(manifest['version'], 2)
        self.assertEqual(set(manifest['entries']), {name.as_posix() for name in self.files})
        p.seed(self.dest, self.cache)
        self.assertFalse((self.dest / 'artifacts/build/cache/receipts').exists())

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
        dest = self.dest / self.files[0]
        dest.parent.mkdir(parents=True)
        dest.write_bytes(b'PR build output')
        with self.assertRaisesRegex(ValueError, 'Refusing to overwrite'):
            p.seed(self.dest, self.cache)
        dest.unlink()
        outside = self.base / 'outside'
        outside.write_bytes(b'compiled artifact')
        dest.symlink_to(outside)
        with self.assertRaisesRegex(ValueError, 'Symlink'):
            p.seed(self.dest, self.cache)

    def test_stage_and_fresh_container_paths_have_identical_tool_identity(self):
        tools = '/mise/bin:/vcpkg:/sysroot/bin'
        cargo = '/opt/lumyte/cargo/bin'
        base = '/usr/local/bin:/usr/bin:/bin'
        results = []
        for path in (tools + ':' + cargo + ':' + base,
                     cargo + ':' + tools + ':' + cargo + ':' + base):
            with self.subTest(path=path), patch.dict(recipe.os.environ, {'PATH': path}):
                recipe.normalize_tool_environment()
                results.append(recipe.os.environ['PATH'])
                recipe.normalize_tool_environment()
                self.assertEqual(recipe.os.environ['PATH'], results[-1])
        self.assertEqual(results, [cargo + ':' + tools + ':' + base] * 2)

    def test_warm_probe_requires_cache_hit_and_rejects_every_build(self):
        project = self.root / 'src/arbitrary/Native.proj'
        project.parent.mkdir(parents=True)
        project.touch()
        for text, accepted in [('Cache hit: arbitrary-key', True),
                               ('Cache hit: arbitrary-key\nExecute Build: another-key', False),
                               ('Execute Build: arbitrary-key', False), ('', False)]:
            with self.subTest(text=text), patch.object(recipe, 'ROOT', self.root), \
                    patch.object(Path, 'cwd', return_value=self.root), \
                    patch.object(Path, 'read_text', return_value='/prepared/python'), \
                    patch.object(recipe, 'build', return_value=text) as build, \
                    patch('sys.argv', ['precompile-cargo.py', 'native', '--warm-only',
                                       '--logs', str(self.base / 'logs')]), \
                    patch.dict(recipe.os.environ, {}, clear=False):
                if accepted:
                    recipe.main()
                else:
                    with self.assertRaisesRegex(ValueError, 'without compilation'):
                        recipe.main()
                self.assertEqual(build.call_count, 1)
                self.assertTrue(build.call_args.kwargs['prepared'])


if __name__ == '__main__':
    unittest.main()

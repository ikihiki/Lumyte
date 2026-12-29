"""Exercise documentation runtime caching and verified Chrome setup behavior."""
import os
import json
import subprocess
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import documentation_cache as cache

ROOT = Path(__file__).resolve().parents[2]


class RuntimeCacheTests(unittest.TestCase):
    def test_chrome_manifest_uses_provisioned_node_and_keeps_integrity_check(self):
        setup = (ROOT / 'tools/docs/browser-tests/setup-chrome.sh').read_text()
        self.assertNotIn('$(jq ', setup)
        self.assertIn('sha256sum --check --strict', setup)
        prefix = setup.split('target=', 1)[0]
        manifest = json.loads((ROOT / 'tools/ci/container/chrome.json').read_text())
        for field in ('url', 'sha256', 'version'):
            result = subprocess.run(['bash', '-c', prefix + '\nmanifest_value ' + field],
                                    cwd=ROOT, text=True, capture_output=True, check=True)
            self.assertEqual(result.stdout, manifest[field])
        invalid = subprocess.run(['bash', '-c', prefix + '\nmanifest_value missing'],
                                 cwd=ROOT, text=True, capture_output=True)
        self.assertNotEqual(invalid.returncode, 0)


    def test_prose_is_separate_from_executable_code_and_metadata(self):
        text = "説明\n<!-- lumyte:example id=hello kind=drawing2d -->\n\n```csharp\nDraw();\n```\n"
        self.assertEqual(cache.examples(text), cache.examples(text.replace('説明', '見出し') + '本文'))
        for change in [text.replace('Draw', 'Read'), text.replace('hello', 'new-id'),
                       text.replace('drawing2d', 'signals'), text.replace('説明', '## Playground'),
                       text.replace('```', '~~~~'), text.replace('\n\n', '\ninvalid\n'),
                       text.replace('csharp', 'js'), '\n' + text, text + '<!-- lumyte:verify -->']:
            self.assertNotEqual(cache.examples(text), cache.examples(change))
        for fence in ('````', '~~~'):
            self.assertNotEqual(cache.examples(f'{fence}csharp\n```\nA\n{fence}'),
                                cache.examples(f'{fence}csharp\n```\nB\n{fence}'))

    def test_engine_font_and_toolchain_change_key(self):
        image = 'registry/tool@sha256:' + 'a' * 64
        with patch.object(cache.subprocess, 'check_output') as git:
            git.return_value = b'100644 111 0\tsrc/engine.cs\0'
            base = cache.cache_key(image)
            self.assertNotEqual(base, cache.cache_key(image[:-1] + 'b'))
            for entry in (b'100644 222 0\tsrc/engine.cs\0', b'100644 111 0\tsamples/font.otf\0'):
                git.return_value = entry
                self.assertNotEqual(base, cache.cache_key(image))
            with self.assertRaises(ValueError):
                cache.cache_key('registry/tool:latest')

    def test_staging_is_complete_and_never_overwrites_generated_html(self):
        cwd = Path.cwd()
        with tempfile.TemporaryDirectory() as directory:
            os.chdir(directory)
            try:
                wasm = cache.HOST / '_framework/dotnet.native.test.wasm'
                wasm.parent.mkdir(parents=True)
                wasm.write_bytes(b'wasm')
                page = cache.SITE / 'guides/test'
                page.mkdir(parents=True)
                poster = page / 'previews.json'
                poster.write_text('{"example": "image"}')
                (page / 'index.html').write_text('old')
                cache.stage()
                self.assertTrue(cache.valid())
                (page / 'index.html').write_text('new')
                poster.write_text('{}')
                cache.apply()
                self.assertIn('image', poster.read_text())
                self.assertEqual('new', (page / 'index.html').read_text())
                (page / 'controls.json').write_text('{}')
                with self.assertRaises(ValueError):
                    cache.apply()
                wasm.write_bytes(b'partial')
                self.assertFalse(cache.valid())
                wasm.unlink()
                self.assertFalse(cache.valid())
            finally:
                os.chdir(cwd)

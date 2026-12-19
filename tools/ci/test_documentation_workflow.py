"""Run: python3 -m unittest discover -s tools/ci -p test_documentation_workflow.py."""
import os
import json
import subprocess
from pathlib import Path
import re
import tempfile
import unittest
from unittest.mock import patch
import xml.etree.ElementTree as ET

import documentation_cache as cache

ROOT = Path(__file__).resolve().parents[2]
WORKFLOW = ROOT / '.github/workflows/documentation-site.yml'


class DocumentationWorkflowTests(unittest.TestCase):
    def setUp(self):
        self.source = WORKFLOW.read_text()
        self.checks = WORKFLOW.with_name('documentation-checks.yml').read_text()
        self.native = self.checks.split('  documentation-tests:\n', 1)[1].split('  browser-regression:', 1)[0]
        self.jobs = dict(re.findall(r'^  ([\w-]+):\n(.*?)(?=^  [\w-]+:\n|\Z)',
                                    self.source.split('jobs:\n', 1)[1], re.M | re.S))

    def test_native_and_browser_have_independent_workspaces(self):
        for lane in (self.jobs['build'], self.native):
            self.assertIn('    needs: images\n', lane)
            self.assertIn('uses: actions/checkout@', lane)
            self.assertIn('ref: ${{ github.event.pull_request.head.sha || github.sha }}', lane)
        self.assertNotIn('dotnet test', self.jobs['build'])
        self.assertNotIn('--publish-browser', self.native)

    def test_shared_native_dependencies_are_built_together(self):
        solution = ET.parse(ROOT / 'tools/docs/Documentation.Tests.slnx')
        projects = [p.attrib['Path'] for p in solution.findall('Project')]
        self.assertEqual(len(projects), 2)
        self.assertEqual({Path(p).name for p in projects},
                         {'Lumyte.Documentation.Tests.csproj', 'Lumyte.Documentation.Tests.Integration.csproj'})
        for project in projects:
            self.assertTrue((ROOT / 'tools/docs' / project).is_file())
        lane = self.native
        build = lane.index('dotnet build tools/docs/Documentation.Tests.slnx -c Release')
        for project in projects:
            command = f'dotnet test tests/Tools/Lumyte.Documentation.Tests/{Path(project).name} -c Release --no-build --no-restore'
            self.assertGreater(lane.index(command), build)
        self.assertNotIn('continue-on-error', lane)

    def test_browser_proof_and_publication_validation_remain_required(self):
        lane = self.jobs['build']
        self.assertIn('node tools/docs/deploy/validate.mjs artifacts/documentation-site', lane)
        self.assertIn('flags=(--capture-previews)', lane)
        self.assertIn('if [[ "$GITHUB_EVENT_NAME" == pull_request ]]; then\n            flags+=(--preview-only)\n          fi', lane)
        self.assertIn('verify.mjs artifacts/documentation-site "${flags[@]}"', lane)
        self.assertIn("if: github.event_name == 'push'", self.jobs['release-tests'])
        self.assertIn("uses: ./.github/workflows/documentation-checks.yml", self.jobs['release-tests'])
        self.assertIn("  workflow_call:", self.checks)
        self.assertIn("if: failure()", lane)
        self.assertIn("LUMYTE_REQUIRE_SOFTWARE_WEBGPU: '1'", lane)
        self.assertNotIn('continue-on-error', lane)
        self.assertLess(lane.index('verify.mjs'), lane.index('name: documentation-site\n'))

    def test_deployment_waits_for_whole_workflow_success(self):
        deploy = (ROOT / '.github/workflows/documentation-deploy.yml').read_text()
        self.assertIn('workflows: [Documentation site]', deploy)
        self.assertIn("github.event.workflow_run.conclusion == 'success'", deploy)

    def test_superseded_runs_are_cancelled(self):
        self.assertIn('group: documentation-site-${{ github.event.pull_request.number || github.ref }}', self.source)
        self.assertIn('cancel-in-progress: true', self.source)

    def test_workflow_regressions_run_in_ci(self):
        self.assertIn('python3 -m unittest discover -s tools/ci -p test_documentation_workflow.py', self.jobs['images'])
        self.assertIn("'tools/ci/test_documentation_workflow.py'", self.source)

    def test_checks_follow_the_same_changes_and_use_only_read_permissions(self):
        paths = re.findall(r'^    paths: (.+)$', self.source + self.checks, re.M)
        self.assertEqual(len(paths), 3)
        self.assertEqual(len(set(paths)), 1)
        self.assertNotRegex(self.checks, r'pull_request_target|workflow_run|: write|CLOUDFLARE|continue-on-error')
        self.assertIn('cancel-in-progress: true', self.checks)
        browser = self.checks.split('  browser-regression:\n')[1]
        self.assertIn("github.event_name == 'pull_request'", browser)
        self.assertIn('preview-artifact.mjs', browser)
        self.assertIn('artifact-ids: ${{ steps.preview.outputs.artifact }}', browser)
        self.assertIn('Source: $SOURCE_SHA', browser)
        self.assertIn('validate.mjs artifacts/documentation-site', browser)
        self.assertIn('verify.mjs artifacts/documentation-site --capture-previews --reuse-previews', browser)
        self.assertNotIn('--preview-only', browser)
        self.assertNotIn('--publish-browser', browser)
        for lane in (self.jobs['build'], browser):
            self.assertIn('bash tools/docs/browser-tests/setup-chrome.sh', lane)
            self.assertIn("LUMYTE_REQUIRE_SOFTWARE_WEBGPU: '1'", lane)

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

    def test_only_pr_may_restore_exact_cache_and_pages_are_always_regenerated(self):
        lane = self.jobs['build']
        restore = lane.split('actions/cache/restore@')[1].split('      - name:')[0]
        self.assertIn("github.event_name == 'pull_request'", restore)
        self.assertNotIn('restore-keys:', lane)
        self.assertNotIn('artifacts/documentation-site', restore)
        self.assertIn("steps.cache.outputs.cache-hit == 'true'", lane)
        self.assertIn('documentation_cache.py check', lane)
        self.assertIn('--browser-root artifacts/documentation-browser/wwwroot --commit "$SOURCE_SHA"', lane)
        self.assertIn('--publish-browser --commit "$SOURCE_SHA"', lane)


class RuntimeCacheTests(unittest.TestCase):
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

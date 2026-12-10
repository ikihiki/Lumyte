"""End-to-end checks: run real Markdown through the pinned .NET SDK."""

import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

from run_example import ROOT

DOCUMENT = ROOT / 'docs/features/signals/README.md'
REFERENCE = 'src/Core/Lumyte.Signals/Lumyte.Signals.csproj'


class ExecutionTests(unittest.TestCase):
    def run_document(self, text):
        directory = ROOT / 'artifacts' / 'markdown-example-tests'
        directory.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(dir=directory) as temporary:
            document = Path(temporary) / 'README.md'
            document.write_text(text, encoding='utf-8')
            result = subprocess.run(
                [sys.executable, str(ROOT / 'tools/markdown/run_example.py'),
                 str(document), '--reference', REFERENCE,
                 '--dotnet', os.environ.get('LUMYTE_EXAMPLE_DOTNET', 'dotnet')],
                cwd=ROOT, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                timeout=180, check=False)
            return result, document

    def test_document_runs_shared_state_and_assertions(self):
        result, _ = self.run_document(DOCUMENT.read_text(encoding='utf-8'))
        self.assertEqual(0, result.returncode, result.stdout)
        self.assertIn('Generated 3 blocks:', result.stdout)
        self.assertIn('PASS: initial observation, batched update, and subscription cleanup.', result.stdout)

    def test_wrong_expectation_fails(self):
        text = DOCUMENT.read_text(encoding='utf-8').replace('doubled.Value != 6', 'doubled.Value != 7')
        result, _ = self.run_document(text)
        self.assertNotEqual(0, result.returncode, result.stdout)
        self.assertIn('Disposing the effect must stop observation, not the model.', result.stdout)
        self.assertNotIn('PASS:', result.stdout)

    def test_compiler_error_points_to_markdown_line(self):
        text = DOCUMENT.read_text(encoding='utf-8').replace('count.Value = 3;', 'count.DoesNotExist = 3;')
        line = text.splitlines().index('count.DoesNotExist = 3;') + 1
        result, document = self.run_document(text)
        self.assertNotEqual(0, result.returncode, result.stdout)
        self.assertIn('error CS1061', result.stdout)
        self.assertIn(f'{document}({line},', result.stdout)


if __name__ == '__main__':
    unittest.main()

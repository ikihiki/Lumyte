"""Run independent 2D recordings with the real product; requires Slang build tools."""

import os
import subprocess
import sys
import unittest

from run_example import ROOT


class DrawingExecutionTests(unittest.TestCase):
    def test_each_example_runs_alone(self):
        for example, other in [('rectangle', 'circle'), ('circle', 'rectangle')]:
            with self.subTest(example=example):
                result = subprocess.run(
                    [sys.executable, str(ROOT / 'tools/markdown/run_example.py'),
                     'docs/features/graphics/drawing2d/shapes.md', '--example', example,
                     '--reference', 'src/Graphics/Lumyte.Graphics.Drawing2D/Lumyte.Graphics.Drawing2D.csproj',
                     '--dotnet', os.environ.get('LUMYTE_EXAMPLE_DOTNET', 'dotnet')],
                    cwd=ROOT, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                    timeout=300, check=False)
                self.assertEqual(0, result.returncode, result.stdout)
                self.assertIn('Generated 1 blocks:', result.stdout)
                self.assertIn(f'PASS {example}:', result.stdout)
                self.assertNotIn(f'PASS {other}:', result.stdout)


if __name__ == '__main__':
    unittest.main()

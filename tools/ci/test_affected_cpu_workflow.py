"""Dependency-free contracts for strict CPU workflow and cache trust boundaries."""
import contextlib
import io
import itertools
import json
import os
from pathlib import Path
import textwrap
import unittest
from unittest.mock import patch

WORKFLOW = Path(__file__).resolve().parents[2] / '.github/workflows/composition.yml'


def block(name):
    lines = WORKFLOW.read_text(encoding='utf-8').splitlines()
    start = lines.index(f'  {name}:') + 1
    end = next((i for i in range(start, len(lines)) if lines[i] and not lines[i].startswith('    ')), len(lines))
    return '\n'.join(lines[start:end])


class AffectedCpuWorkflowTests(unittest.TestCase):
    def test_producer_and_safe_snapshots(self):
        affected = block('cpu-affected-linux-x64')
        self.assertIn("if: github.event_name == 'pull_request'", affected)
        self.assertIn('fetch-depth: 0', affected)
        self.assertIn('persist-credentials: false', affected)
        self.assertIn('mode: build', affected)
        self.assertNotIn('PREBUILT_CONSUMER', affected)
        self.assertIn('--base "$CPU_BASE_SHA" --head HEAD', affected)
        self.assertNotIn('--base ${{', affected)
        self.assertIn('dotnet build build -c Release', affected)

    def test_no_error_fallback(self):
        affected = block('cpu-affected-linux-x64')
        self.assertNotIn('continue-on-error', affected)
        self.assertNotIn('|| true', affected)
        self.assertIn('set -o pipefail', affected)
        old_cpu = block('cpu-linux-x64')
        header = old_cpu.split('    runs-on:', 1)[0]
        self.assertNotIn('if:', header)
        self.assertNotIn('cpu-affected-linux-x64', old_cpu)
        self.assertIn('    - resolve-ci-images', header)
        self.assertIn('    - native-build-linux-x64', header)
        workflow = WORKFLOW.read_text(encoding='utf-8')
        for removed in ('steps.route', 'outputs.mode', '--ci-route-file',
                        'cpu-route.json', 'Validate completed CPU route',
                        "mode == 'affected'", "mode == 'legacy'"):
            self.assertNotIn(removed, workflow)
        self.assertNotIn('    outputs:', affected)

    def test_pr_cache_namespace_and_no_receipts(self):
        affected = block('cpu-affected-linux-x64')
        self.assertIn('actions/cache/restore@', affected)
        self.assertIn('actions/cache/save@', affected)
        self.assertEqual(affected.count('path: artifacts/build/cache/entries'), 2)
        for line in affected.splitlines():
            if 'cpu-engine-v1-' in line:
                self.assertIn('pr-${{ github.event.pull_request.number }}', line)
                self.assertIn("hashFiles('global.json')", line)
                self.assertIn("hashFiles('modules/build/src/**/*.cs'", line)
        self.assertIn('${{ github.sha }}', affected)
        self.assertIn("if: steps.engine-cache.outputs.cache-hit != 'true'", affected)
        self.assertLess(affected.index('--target CiCpu'), affected.index('actions/cache/save@'))

    def test_boundaries_and_failure_diagnostics(self):
        for name in ('cpu-linux-x64', 'cpu-affected-linux-x64'):
            body = block(name)
            for test in ('test_virtual_scroll_boundaries.py', 'test_ui_test_boundaries.py', 'test_fake_input_boundaries.py'):
                self.assertIn(test, body)
            self.assertIn('if: always()', body)
        self.assertIn('artifacts/plans/', block('cpu-affected-linux-x64'))
        self.assertIn('artifacts/test-results/', block('cpu-affected-linux-x64'))

    def test_aggregate_event_routing_truth_table(self):
        body = block('ci-success')
        self.assertIn('if: always()', body)
        script = body.split("python3 - <<'PYTHON'\n", 1)[1].split('\n        PYTHON', 1)[0]
        script = textwrap.dedent(script)
        for event, affected, old_cpu, other in itertools.product(
                ('pull_request', 'push', 'workflow_dispatch'),
                ('success', 'failure', 'cancelled', 'skipped'),
                ('success', 'failure', 'cancelled', 'skipped'),
                ('success', 'failure', 'cancelled', 'skipped')):
            needs = {'other': {'result': other},
                     'cpu-affected-linux-x64': {'result': affected},
                     'cpu-linux-x64': {'result': old_cpu}}
            expected = (other == 'success' and old_cpu == 'success' and
                        affected == ('success' if event == 'pull_request' else 'skipped'))
            with patch.dict(os.environ, CI_NEEDS=json.dumps(needs), CI_EVENT=event):
                try:
                    with contextlib.redirect_stdout(io.StringIO()):
                        exec(compile(script, '<aggregate>', 'exec'), {})
                    actual = True
                except AssertionError:
                    actual = False
            self.assertEqual(actual, expected, (event, affected, old_cpu, other))


if __name__ == '__main__':
    unittest.main()

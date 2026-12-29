"""Check bounded optional cache persistence without relaxing required test steps."""
from pathlib import Path
import unittest
import yaml

ROOT = Path(__file__).resolve().parents[2]


def load(path):
    return yaml.safe_load((ROOT / path).read_text())


class BuildCacheCheckpointTests(unittest.TestCase):
    def test_default_cache_behavior_is_preserved_and_restore_only_has_no_post_save(self):
        action = load(".github/actions/cache-build-artifacts/action.yml")
        self.assertEqual(action["inputs"]["save"]["default"], "true")
        steps = action["runs"]["steps"]
        auto = next(step for step in steps if step.get("uses", "").startswith("actions/cache@"))
        restore = next(step for step in steps if step.get("id") == "restore")
        self.assertEqual(auto["if"], "inputs.save != 'false'")
        self.assertEqual(restore["if"], "inputs.save == 'false'")
        self.assertTrue(restore["uses"].startswith("actions/cache/restore@"))
        self.assertEqual(auto["with"], restore["with"])
        self.assertEqual(action["outputs"]["primary-key"]["value"], "${{ steps.restore.outputs.cache-primary-key }}")

    def test_initializer_propagates_mode_and_primary_key(self):
        action = load(".github/actions/initialize-ci/action.yml")
        self.assertEqual(action["inputs"]["save-build-cache"]["default"], "true")
        cache = next(step for step in action["runs"]["steps"] if step.get("id") == "artifacts")
        self.assertEqual(cache["with"]["save"], "${{ inputs.save-build-cache }}")
        self.assertEqual(action["outputs"]["build-cache-key"]["value"], "${{ steps.artifacts.outputs.primary-key }}")

    def test_documentation_runs_required_tests_before_bounded_optional_checkpoint(self):
        job = load(".github/workflows/documentation-checks.yml")["jobs"]["documentation-tests"]
        self.assertEqual(job["timeout-minutes"], 30)
        steps = job["steps"]
        initialize = next(step for step in steps if step.get("id") == "initialize")
        self.assertEqual(initialize["with"]["save-build-cache"], "false")
        prepare = next(step for step in steps if step.get("name") == "Prepare documentation build artifacts in SDK output paths")
        self.assertIn("--managed-build-parallelism 4", prepare["run"])
        self.assertTrue(prepare["run"].startswith("dotnet build/bin/Release/net10.0/_build.dll "))
        self.assertNotIn("dotnet run", prepare["run"])
        tests = [step for step in steps if step.get("name", "").startswith("Run documentation ")]
        self.assertEqual(len(tests), 2)
        for step in tests:
            self.assertNotIn("continue-on-error", step)
            self.assertIn("--no-build --no-restore", step["run"])
        checkpoint = next(step for step in steps if step.get("uses", "").startswith("actions/cache/save@"))
        self.assertTrue(checkpoint["continue-on-error"])
        self.assertEqual(checkpoint["timeout-minutes"], 1)
        self.assertIn("success()", checkpoint["if"])
        self.assertTrue(all(steps.index(step) < steps.index(checkpoint) for step in tests))
        self.assertEqual(checkpoint["with"]["key"], "${{ steps.initialize.outputs.build-cache-key }}")
        self.assertEqual(set(checkpoint["with"]["path"].splitlines()),
                         {"artifacts/build/cache/entries", "artifacts/build/cache/commits"})


if __name__ == "__main__":
    unittest.main()

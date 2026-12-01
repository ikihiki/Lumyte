"""No downloads: synthetic files and mocked mise processes only."""
import contextlib
import hashlib
import io
import json
import os
from pathlib import Path
import stat
import tempfile
import tomllib
import unittest
from unittest.mock import patch

import tool_download_evidence as evidence


class EvidenceTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix="tool-evidence-test-")
        self.addCleanup(self.temp.cleanup)
        self.base = Path(self.temp.name)
        self.repo = self.base / "repo"
        self.root = self.base / "owned"
        self.output = self.base / "evidence"
        self.repo.mkdir()
        self.root.mkdir()
        self.good = b"PK\x03\x04synthetic control, never executed"
        config = []
        lock = []
        for tool, version, folder, filename in evidence.TARGETS:
            checksum = "sha256:" + hashlib.sha256(self.good).hexdigest()
            url = "https://github.com/example/release/" + filename
            pin = 'url = "' + url + '"\nchecksum = "' + checksum + '"\n'
            config.append('[tools."' + tool + '".platforms.linux-x64]\n' + pin)
            lock.append('[[tools."' + tool + '"]]\nversion = "' + version +
                        '"\n[tools."' + tool + '".platforms.linux-x64]\n' + pin)
            path = self.root / "data/downloads" / folder / version / filename
            path.parent.mkdir(parents=True)
            path.write_bytes(self.good)
        (self.repo / "mise.toml").write_text("\n".join(config))
        (self.repo / "mise.lock").write_text("\n".join(lock))
        (self.repo / "tools/setup").mkdir(parents=True)
        (self.repo / "tools/setup/mise-bootstrap.json").write_text('{"version":"2026.10.3"}')

    def body(self, index=0):
        _, version, folder, filename = evidence.TARGETS[index]
        return self.root / "data/downloads" / folder / version / filename

    def collect(self, code=0):
        return evidence.collect(self.repo, self.root, self.output, code, "2026.10.3", b"", False,
                                {"HTTPS_PROXY": "private-proxy-value", "X_HEADER": "hidden-header"})

    def test_success_is_inconclusive_control_with_same_config_lock_pins(self):
        before = [(self.repo / name).read_bytes() for name in ("mise.toml", "mise.lock")]
        result = self.collect()
        self.assertEqual(result["verdict"], "inconclusive-no-target-mismatch-observed")
        self.assertTrue(all(x["classification"] == "success-control" and x["config_lock_pin_equal"]
                            for x in result["targets"]))
        self.assertEqual(result["routing_environment_names_only"], ["HTTPS_PROXY", "X_HEADER"])
        self.assertEqual(before, [(self.repo / name).read_bytes() for name in ("mise.toml", "mise.lock")])
        self.assertNotIn("private-proxy-value", (self.output / "manifest.json").read_text())

    def test_corrupt_executable_body_is_retained_inert_and_never_invoked(self):
        bad = b"#!/bin/sh\necho must-not-run > execution-marker\n"
        self.body().write_bytes(bad)
        self.body().chmod(0o755)
        result = self.collect(100)
        self.assertEqual(result["install_exit_code"], 100)
        self.assertEqual(result["verdict"], "mismatching-bytes-retained")
        retained = self.output / result["targets"][0]["retained_file"]
        self.assertEqual(retained.read_bytes(), bad)
        self.assertFalse(retained.stat().st_mode & (stat.S_IXUSR | stat.S_IXGRP | stat.S_IXOTH))
        self.assertFalse((self.repo / "execution-marker").exists())

    def test_allowlist_ignores_unknown_files_and_rejects_symlinks_and_hardlinks(self):
        (self.root / "secret.env").write_text("not for upload")
        self.body().unlink()
        self.body().symlink_to(self.root / "secret.env")
        self.body(1).unlink()
        os.link(self.root / "secret.env", self.body(1))
        result = self.collect(1)
        self.assertTrue(all(x["classification"] == "missing-or-unsafe-file" for x in result["targets"]))
        self.assertEqual(sorted(p.name for p in self.output.iterdir()),
                         ["manifest.json", "mise-debug.sanitized.log"])

    def test_body_total_cap_and_truncation_are_explicit(self):
        with patch.object(evidence, "BODY_CAP", 5):
            result = self.collect()
        self.assertEqual(sum(x["retained_bytes"] for x in result["targets"]), 5)
        self.assertTrue(all(x["truncated"] for x in result["targets"]))
        self.assertTrue(all(x["size_bytes"] == len(self.good) for x in result["targets"]))

    def test_log_redaction_drops_header_values_and_url_credentials_queries_fragments(self):
        raw = (b"GET https://user:pass@release-assets.githubusercontent.com/path?sig=abc#fragment 200 OK\n"
               b"GET Authorization: Bearer highly-sensitive\n"
               b"http:ninja@1.13.2 proxy=http://private:9999\n"
               b"unrelated environment dump TOP_SECRET=highly-sensitive\n"
               b"Actual: sha256:1234 highly-sensitive\n")
        value = evidence.sanitize_log(raw, {"GH_TOKEN": "highly-sensitive"})
        self.assertIn("https://release-assets.githubusercontent.com/path 200 OK", value)
        for forbidden in ("user:pass", "sig=abc", "fragment", "highly-sensitive", "private:9999", "TOP_SECRET"):
            self.assertNotIn(forbidden, value)

    def test_mismatched_config_lock_pin_fails_closed(self):
        path = self.repo / "mise.lock"
        path.write_text(path.read_text().replace('https://github.com/', 'https://other.example/'))
        with self.assertRaises(ValueError):
            self.collect()

    def fake_run(self, status, collect_error=False, raw=b"GET https://github.com/a 200 OK\n"):
        class Child:
            stdout = io.BytesIO(raw)
            def wait(self):
                return status
        with patch.object(evidence.subprocess, "run") as version, patch.object(evidence.subprocess, "Popen") as process:
            version.return_value.stdout = "2026.10.3\n"
            process.return_value = Child()
            if collect_error:
                self.output.mkdir()
            result = evidence.run(self.base / "verified-fake-mise", self.repo, self.root, self.output, {})
            self.assertEqual(process.call_args.args[0][1:], ["install", "--locked"])
            self.assertEqual(process.call_args.kwargs["cwd"], self.repo)
            self.assertEqual(process.call_count, 1)  # Never retry checksum failures.
            return result

    def test_original_status_100_preserved(self):
        self.assertEqual(self.fake_run(100), 100)

    def test_original_status_100_preserved_despite_collector_error(self):
        self.assertEqual(self.fake_run(100, collect_error=True), 100)

    def test_success_status_zero_preserved_but_report_remains_inconclusive(self):
        self.assertEqual(self.fake_run(0), 0)
        result = json.loads((self.output / "manifest.json").read_text())
        self.assertEqual(result["verdict"], "inconclusive-no-target-mismatch-observed")

    def test_original_status_1_preserved_despite_collector_error(self):
        self.assertEqual(self.fake_run(1, collect_error=True), 1)

    def test_collector_error_cannot_turn_success_into_false_evidence_success(self):
        self.assertEqual(self.fake_run(0, collect_error=True), 1)

    def test_signal_status_and_log_truncation(self):
        with patch.object(evidence, "LOG_CAP", 8):
            self.assertEqual(self.fake_run(-15), 143)
        self.assertTrue(json.loads((self.output / "manifest.json").read_text())["log_truncated"])

    def test_actual_repository_config_and_quoted_lock_schema(self):
        repo = Path(__file__).resolve().parents[2]
        # Read the real tracked inputs, not a reconstructed nested TOML fixture.
        result = evidence.collect(repo, self.root, self.output, 0, "2026.10.3", b"", False, {})
        self.assertEqual(len(result["targets"]), 2)
        self.assertTrue(all(item["config_lock_pin_equal"] for item in result["targets"]))

    def test_flat_nested_and_identical_dual_platform_pin(self):
        pin = {"url": "https://github.com/asset", "checksum": "sha256:1234"}
        for value in ({"platforms.linux-x64": pin}, {"platforms": {"linux-x64": pin}},
                      {"platforms.linux-x64": pin, "platforms": {"linux-x64": pin}}):
            self.assertEqual(evidence.lock_platform_pin(value, "linux-x64"), pin)

    def test_conflicting_missing_and_malformed_platform_pins_fail_closed(self):
        pin = {"url": "https://github.com/a", "checksum": "sha256:1234"}
        values = [{}, {"platforms": {}}, {"platforms.linux-x64": {}},
                  {"platforms": "not-table"}, {"platforms.linux-x64": "not-table"},
                  {"platforms.linux-x64": pin, "platforms": {"linux-x64": {**pin, "checksum": "sha256:9999"}}}]
        for value in values:
            with self.subTest(value=value), self.assertRaises(ValueError):
                evidence.lock_platform_pin(value, "linux-x64")

    def test_real_repository_pin_schemas_agree_with_exact_config_for_both_tools(self):
        repo = Path(__file__).resolve().parents[2]
        config = tomllib.loads((repo / "mise.toml").read_text())
        lock = tomllib.loads((repo / "mise.lock").read_text())
        for tool, version, _, _ in evidence.TARGETS:
            locked = next(item for item in lock["tools"][tool] if item["version"] == version)
            self.assertIn("platforms.linux-x64", locked)
            self.assertNotIn("platforms", locked)
            self.assertEqual(evidence.lock_platform_pin(locked, "linux-x64"),
                             config["tools"][tool]["platforms"]["linux-x64"])

    def test_schema_failure_retains_status_and_safe_log_before_parsing(self):
        (self.repo / "mise.lock").write_text("not valid toml !!!")
        with contextlib.redirect_stdout(io.StringIO()) as console:
            status = self.fake_run(100, raw=b"GET https://github.com/a?sig=private 200 OK\nGET Authorization: private\n")
        self.assertEqual(status, 100)
        self.assertIn('"install_exit_code": 100', console.getvalue())
        fallback = self.output.with_name(self.output.name + "-status")
        value = json.loads((fallback / "status.json").read_text())
        self.assertEqual(value["install_exit_code"], 100)
        self.assertEqual(value["verdict"], "status-only-not-proof-of-body-retention")
        self.assertNotIn("private", (fallback / "mise-debug.sanitized.log").read_text())
        self.assertFalse((self.output / "manifest.json").exists())

    def test_fallback_survives_existing_collector_output_without_overwriting(self):
        self.output.mkdir()
        marker = self.output / "unrelated.txt"
        marker.write_text("preserve")
        with contextlib.redirect_stdout(io.StringIO()):
            # No new body parsing/writes in an unexpected existing main output.
            self.assertEqual(self.fake_run(1), 1)
        self.assertEqual(marker.read_text(), "preserve")
        fallback = self.output.with_name(self.output.name + "-status")
        self.assertEqual(json.loads((fallback / "status.json").read_text())["install_exit_code"], 1)

    def test_both_io_failures_still_print_original_status(self):
        with patch.object(evidence, "write_status_fallback", side_effect=OSError("hidden")), \
                patch.object(evidence, "collect", side_effect=OSError("hidden")), \
                contextlib.redirect_stdout(io.StringIO()) as console:
            self.assertEqual(self.fake_run(100), 100)
        self.assertIn('"install_exit_code": 100', console.getvalue())
        self.assertNotIn("hidden", console.getvalue())

    def test_existing_or_symlink_fallback_is_rejected_without_overwrite(self):
        fallback = self.output.with_name(self.output.name + "-status")
        fallback.symlink_to(self.repo, target_is_directory=True)
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(self.fake_run(0), 1)
        self.assertFalse((self.repo / "status.json").exists())
        self.assertTrue(fallback.is_symlink())

    def test_second_pin_conflict_prevents_any_body_retention(self):
        path = self.repo / "mise.lock"
        text = path.read_text()
        old = "https://github.com/example/release/clang-format-22_linux-amd64"
        self.assertIn(old, text)
        path.write_text(text.replace(old, "https://other.example/wrong"))
        with self.assertRaises(ValueError):
            self.collect()
        self.assertEqual(list(self.output.iterdir()), [])

    def test_status_fallback_is_bounded_private_and_has_no_body_claim(self):
        with patch.object(evidence, "LOG_CAP", 8):
            evidence.write_status_fallback(self.output, 1, b"GET https://github.com/a?sig=private 200 OK\n", True, {})
        fallback = self.output.with_name(self.output.name + "-status")
        report = json.loads((fallback / "status.json").read_text())
        self.assertEqual(report["install_exit_code"], 1)
        self.assertTrue(report["sanitized_log_truncated"])
        self.assertTrue(report["log_truncated"])
        self.assertLessEqual((fallback / "mise-debug.sanitized.log").stat().st_size, 8)
        self.assertEqual(sorted(p.name for p in fallback.iterdir()), ["mise-debug.sanitized.log", "status.json"])
        self.assertEqual((fallback / "status.json").stat().st_mode & 0o777, 0o600)
        self.assertNotIn("mismatching-bytes-retained", json.dumps(report))

    def test_atomic_writer_refuses_existing_and_symlink_destinations(self):
        destination = self.base / "existing"
        destination.write_bytes(b"preserve")
        with self.assertRaises(FileExistsError):
            evidence.atomic_write(destination, b"replacement")
        self.assertEqual(destination.read_bytes(), b"preserve")
        link = self.base / "link"
        link.symlink_to(destination)
        with self.assertRaises(FileExistsError):
            evidence.atomic_write(link, b"replacement")

    def test_workflow_exact_branch_permissions_and_artifact_allowlist(self):
        workflow = Path(__file__).resolve().parents[2] / ".github/workflows/tool-download-evidence.yml"
        text = workflow.read_text()
        self.assertIn("- diag/tool-download-evidence-20261202", text)
        self.assertNotIn("workflow_dispatch:", text)
        self.assertNotIn("pull_request:", text)
        self.assertIn("persist-credentials: false", text)
        self.assertIn("contents: read", text)
        self.assertIn("timeout-minutes: 20", text)
        self.assertNotIn("continue-on-error", text)
        self.assertNotIn("sudo ", text)
        self.assertNotIn("setup-dotnet@", text)
        self.assertIn("--check --strict", text)
        self.assertIn("MISE_ALWAYS_KEEP_DOWNLOAD=1", text)
        self.assertIn("steps.evidence.outputs.ready == 'true'", text)
        self.assertNotIn("secrets.", text)
        self.assertNotIn("**", text)
        self.assertNotIn(chr(2), text)


if __name__ == "__main__":
    unittest.main()

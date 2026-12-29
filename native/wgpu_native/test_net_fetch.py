"""Local HTTP and fail-closed transport regression tests."""
import hashlib
import io
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
import ssl
import tempfile
import threading
import unittest
from unittest.mock import patch
import urllib.error

import build
import net_fetch


class DownloadTests(unittest.TestCase):
    def test_real_http_503_retries_then_verifies_and_reuses_pinned_bytes(self):
        calls = []
        class Handler(BaseHTTPRequestHandler):
            def do_GET(self):
                calls.append(self.path)
                self.send_response(503 if len(calls) < 3 else 200)
                self.end_headers()
                self.wfile.write(b"pinned")
            def log_message(self, *args):
                pass
        server = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        thread = threading.Thread(target=server.serve_forever, daemon=True)
        thread.start()
        try:
            with tempfile.TemporaryDirectory() as directory, patch.object(net_fetch.time, "sleep") as sleep:
                path = Path(directory) / "archive"
                url = f"http://127.0.0.1:{server.server_port}/archive"
                digest = hashlib.sha256(b"pinned").hexdigest()
                self.assertEqual(build.fetch(url, path, digest), b"pinned")
                self.assertEqual(build.fetch(url, path, digest), b"pinned")
                self.assertEqual(len(calls), 3)
                self.assertEqual(sleep.call_count, 2)
        finally:
            server.shutdown()
            server.server_close()
            thread.join()

    def test_persistent_transient_failure_stops_after_three_attempts(self):
        error = urllib.error.HTTPError("https://example.invalid", 502, "temporary", {}, None)
        with patch.object(net_fetch.urllib.request, "urlopen", side_effect=error) as open_url, patch.object(net_fetch.time, "sleep"):
            with self.assertRaises(urllib.error.HTTPError):
                net_fetch.read_url("https://example.invalid", 1)
            self.assertEqual(open_url.call_count, 3)

    def test_404_and_certificate_failure_are_never_retried(self):
        for error in [urllib.error.HTTPError("https://example.invalid", 404, "missing", {}, None),
                      urllib.error.URLError(ssl.SSLCertVerificationError("invalid certificate"))]:
            with self.subTest(error=type(error).__name__), patch.object(net_fetch.urllib.request, "urlopen", side_effect=error) as open_url, patch.object(net_fetch.time, "sleep") as sleep:
                with self.assertRaises(urllib.error.URLError):
                    net_fetch.read_url("https://example.invalid", 1)
                open_url.assert_called_once()
                sleep.assert_not_called()

    def test_digest_mismatch_is_not_retried_or_written(self):
        with tempfile.TemporaryDirectory() as directory, patch.object(net_fetch.urllib.request, "urlopen", return_value=io.BytesIO(b"wrong")) as open_url, patch.object(net_fetch.time, "sleep") as sleep:
            path = Path(directory) / "archive"
            with self.assertRaisesRegex(RuntimeError, "SHA-256 mismatch"):
                build.fetch("https://example.invalid", path, "0" * 64)
            self.assertFalse(path.exists())
            open_url.assert_called_once()
            sleep.assert_not_called()

    def test_reader_retains_size_bound(self):
        with patch.object(net_fetch.urllib.request, "urlopen", return_value=io.BytesIO(b"123456")):
            self.assertEqual(net_fetch.read_url("https://example.invalid", 1, maximum=4), b"1234")


if __name__ == "__main__":
    unittest.main()

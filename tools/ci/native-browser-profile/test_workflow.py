import unittest,re
from pathlib import Path
ROOT=Path(__file__).resolve().parents[3]
class WorkflowTests(unittest.TestCase):
 def setUp(self):self.w=(ROOT/".github/workflows/browser-native-profile.yml").read_text()
 def test_one_guarded_branch_job(self):
  self.assertIn("branches: [diag/browser-native-profile-20261202]",self.w);self.assertIn("github.repository == "+chr(39)+"ikihiki/Lumyte"+chr(39),self.w);self.assertEqual(re.findall(r"^  ([a-zA-Z0-9_-]+):$",self.w,re.M),["push","profile"]);self.assertNotIn("matrix:",self.w);self.assertNotIn("workflow_dispatch",self.w);self.assertIn("timeout-minutes: 30",self.w)
 def test_public_staging_only(self):
  self.assertIn("path: ${{ runner.temp }}/native-browser-profile/public/",self.w);self.assertNotIn("path: artifacts/test-results",self.w);self.assertNotIn("continue-on-error",self.w)
 def test_preflight_before_download_and_case(self):
  self.assertLess(self.w.index("Same-runner bounded"),self.w.index("Fetch and verify"));self.assertLess(self.w.index("Same-runner bounded"),self.w.index("Original normal"));self.assertIn("python3 tools/ci/native-browser-profile/preflight.py",self.w);self.assertIn("contents: read",self.w);self.assertIn("actions: read",self.w);self.assertNotRegex(self.w,r"sysctl\s+-w|setcap|perf_event_paranoid\s*=")
 def test_pins_and_integrity(self):
  for line in self.w.splitlines():
   if "uses:" in line:self.assertRegex(line,r"@[0-9a-f]{40}$")
  self.assertIn("node-version: 24.21.0",self.w);self.assertIn("chrome-version: 156.0.8078.47",self.w);self.assertIn("440113d73475d867072604d1f6cbf2cd1f6fe2c623758d239716639ab4636b02",self.w);self.assertIn("${{ github.token }}",self.w)
if __name__=="__main__":unittest.main()

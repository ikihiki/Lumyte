import hashlib,unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[3]
class Tests(unittest.TestCase):
 def test_verifier_changes_only_capture_import_and_record(self):
  value=(ROOT/'samples/Lumyte.UI.Transitions.Browser.Sample/verify-browser.mjs').read_text()
  lines=['import { capture as captureComparisonPng } from "../../tools/ci/opacity-one-compare/capture.mjs";'+chr(10),'            captureComparisonPng(result, index, performance.now() - start);'+chr(10)]
  for line in lines:self.assertEqual(value.count(line),1);value=value.replace(line,'',1)
  self.assertEqual(hashlib.sha256(value.encode()).hexdigest(),'74b7592051cbc119fa62626b7bae78b0c37e424c641c3f752706aa3cfbcccde4')
 def test_candidate_source_is_frozen(self):
  p=ROOT/'src/Graphics/Lumyte.Graphics.Drawing2D/Rendering/DrawingProgram2D.cs';self.assertEqual(hashlib.sha256(p.read_bytes()).hexdigest(),'4c923f9f1702b9ba6714e72a279e0048fc412fb4441a52657d60f8fc9d0f256d')
 def test_workflow_is_dedicated_and_no_profile_or_waiver(self):
  s=(ROOT/'.github/workflows/opacity-one-compare.yml').read_text();self.assertIn('branches: [diag/opacity-one-compare-20261203]',s)
  for forbidden in ['continue-on-error','perf record','sysctl','setcap','browser-native-profile/run.py']:self.assertNotIn(forbidden,s)
if __name__=='__main__':unittest.main()

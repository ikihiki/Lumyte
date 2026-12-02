import unittest,tempfile,json
from pathlib import Path
from run import environment,observe_manifests
class Tests(unittest.TestCase):
 def test_native_and_waiver_flags_always_removed(self):
  original={x:'1' for x in ('LUMYTE_ALLOW_KNOWN_BROWSER_TIMEOUT','LUMYTE_QUARANTINE_CONNECTED_PNG_TIMEOUT','LUMYTE_BROWSER_PERF','LUMYTE_BROWSER_NATIVE_DIAGNOSTIC','LUMYTE_BROWSER_NATIVE_SUMMARY_ROOT','LUMYTE_BROWSER_DRAW_TRACE')}
  for draw in (False,True):
   result=environment(original,draw)
   for key in original:
    if key!='LUMYTE_BROWSER_DRAW_TRACE':self.assertNotIn(key,result)
   self.assertEqual(result.get('LUMYTE_BROWSER_DRAW_TRACE'), '1' if draw else None)
 def test_no_native_summary_is_draw_success(self):
  with tempfile.TemporaryDirectory() as d:self.assertEqual(observe_manifests(Path(d))['png19SubmitPartsWithOperations'],0)
 def test_context_is_not_fabricated_as_frame_id(self):
  with tempfile.TemporaryDirectory() as d:
   p=Path(d)/'recorders'/'transitions-sequential-fixture';p.mkdir(parents=True)
   value={'records':[{'kind':'png-start','pngIndex':19},{'pngIndex':19,'diagnostic':{'source':'draw','kind':'submit','commandBuffers':[{'rows':[{'method':'draw'}]}]}}]}
   (p/'manifest.json').write_text(json.dumps(value));r=observe_manifests(Path(d));self.assertEqual(r['png19StartRecords'],1);self.assertEqual(r['png19SubmitPartsWithOperations'],1);self.assertTrue(r['frameAssociation'].startswith('UNKNOWN'))
if __name__=='__main__':unittest.main()

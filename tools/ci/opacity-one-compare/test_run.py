import unittest
from run import env,PLAN
class Tests(unittest.TestCase):
 def test_sequence_is_fixed_and_alternates_order(self):
  self.assertEqual([x[1] for x in PLAN if x[0].startswith('seq-')],['A','B','B','A']);self.assertEqual(len(PLAN),8)
 def test_waivers_profilers_and_throttle_removed(self):
  names=['LUMYTE_ALLOW_KNOWN_BROWSER_TIMEOUT','LUMYTE_QUARANTINE_CONNECTED_PNG_TIMEOUT','LUMYTE_BROWSER_PERF','LUMYTE_BROWSER_NATIVE_DIAGNOSTIC','LUMYTE_BROWSER_NATIVE_SUMMARY_ROOT','LUMYTE_BROWSER_DRAW_TRACE','LUMYTE_BROWSER_CPU_THROTTLE']
  actual=env(dict.fromkeys(names,'1'),'output')
  for n in names:self.assertNotIn(n,actual)
  self.assertEqual(actual['LUMYTE_REQUIRE_SOFTWARE_WEBGPU'],'1')
if __name__=='__main__':unittest.main()

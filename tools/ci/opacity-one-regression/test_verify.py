import unittest
from verify import validate
class Tests(unittest.TestCase):
 def test_skipped_required_gpu_is_not_green(self):
  rows=[dict(name='X.Drawing2DTests.VulkanProgramCapacitiesAsync',method='X.Drawing2DTests.VulkanProgramCapacitiesAsync',outcome='NotExecuted',detail='GPU not enabled')]
  with self.assertRaises(ValueError):validate(rows,[dict(Name=rows[0]['name'])],'gpu','Lumyte.Graphics.Tests')
 def test_empty_or_missing_inventory_method_is_not_green(self):
  with self.assertRaises(ValueError):validate([], [dict(Name='Missing')],'cpu','X')
 def test_unrelated_feature_skip_is_reported_not_passed(self):
  from verify import REQUIRED
  rows=[dict(name='X.'+n,method='X.'+n,outcome='Passed',detail='') for n in REQUIRED[('gpu','Lumyte.Graphics.Tests')]]
  rows.append(dict(name='X.MeshFixture',method='X.MeshFixture',outcome='NotExecuted',detail='feature absent'))
  result=validate(rows,[dict(Name=r['name']) for r in rows],'gpu','Lumyte.Graphics.Tests');self.assertEqual(result['passed'],6);self.assertEqual(len(result['skipped']),1)
 def test_plain_cpu_case_passes(self):
  rows=[dict(name='X.Passes',method='X.Passes',outcome='Passed',detail='')]
  self.assertEqual(validate(rows,[dict(Name='X.Passes')],'cpu','X')['passed'],1)
if __name__=='__main__':unittest.main()

import copy,unittest
from qualify import qualify

def fixture():
 rows=[]
 for i in range(36):
  name='Lumyte.Graphics.Drawing2D.dll' if i==35 else 'Lumyte.Other'+str(i)+'.dll'
  method=dict(token=1,name='Lumyte.Graphics.Drawing2D.DrawingProgram2D::CompilePaint' if i==35 else 'Method',il='same')
  a=dict(resourceHash='same',resourceBytes=0,fieldInitializers=[],normalizedMetadata='same',methods=[method],metadataCopied=True,methodBodiesCopied=True,resourcesCopied=True,fieldDataCopied=True)
  b=copy.deepcopy(a)
  if i==35:b['methods'][0]['il']='candidate'
  rows.append(dict(name=name,baseline=a,candidate=b))
 return dict(rows=rows)
class Tests(unittest.TestCase):
 def test_single_intended_method_delta(self):self.assertTrue(qualify(fixture())['qualified'])
 def test_candidate_drawing_metadata_drift_rejected(self):
  value=fixture();value['rows'][35]['candidate']['normalizedMetadata']='drift'
  with self.assertRaises(ValueError):qualify(value)
 def test_unmodified_method_and_static_data_drift_rejected(self):
  for key,new in [('fieldInitializers',['changed']),('methods',[dict(token=1,name='Method',il='changed')])]:
   value=fixture();value['rows'][0]['candidate'][key]=new
   with self.assertRaises(ValueError):qualify(value)
 def test_unbound_deployed_bytes_rejected(self):
  value=fixture();value['rows'][35]['candidate']['metadataCopied']=False
  with self.assertRaises(ValueError):qualify(value)
if __name__=='__main__':unittest.main()

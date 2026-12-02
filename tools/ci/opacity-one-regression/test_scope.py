import hashlib,subprocess,unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[3]
class Tests(unittest.TestCase):
 def test_production_candidate_unchanged(self):
  p=ROOT/'src/Graphics/Lumyte.Graphics.Drawing2D/Rendering/DrawingProgram2D.cs';self.assertEqual(hashlib.sha256(p.read_bytes()).hexdigest(),'4c923f9f1702b9ba6714e72a279e0048fc412fb4441a52657d60f8fc9d0f256d')
 def test_existing_capacity_loop_and_assertions_unchanged(self):
  name='tests/Graphics/Lumyte.Graphics.Tests/Drawing2DTests.ProgramCapacity.cs';old=subprocess.check_output(['git','show','5d28a37a05ff47695540c2dba966db60aae97a5b:'+name],cwd=ROOT,text=True);new=(ROOT/name).read_text();marker='        foreach ((int layers, int opacity)'
  self.assertEqual(old[old.index(marker):],new[new.index(marker):]);self.assertLess(new.index('await CheckNonunitProgramCapacity256Async(device);'),new.index(marker))
 def test_native_not_browser_only_validation(self):
  value=(ROOT/'.github/workflows/opacity-one-regression.yml').read_text()
  self.assertIn('LUMYTE_GRAPHICS_GPU_TESTS=1',value);self.assertIn('for backend in Vulkan Wgpu',value)
  for forbidden in ['continue-on-error','CustomBeforeMicrosoftCommonTargets','WgslOnly.targets','perf record','sysctl','setcap']:self.assertNotIn(forbidden,value)
if __name__=='__main__':unittest.main()

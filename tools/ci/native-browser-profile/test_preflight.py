import unittest,subprocess
from types import SimpleNamespace
from preflight import probe
class PreflightTests(unittest.TestCase):
 def test_scope_and_success(self):
  calls=[]
  def fake(args,**kw):calls.append((args,kw));return SimpleNamespace(returncode=0)
  r=probe("/usr/lib/linux-tools/test/perf",fake);self.assertEqual(r["status"],"available");a,k=calls[0];self.assertEqual(a[-2:],["--","/usr/bin/true"]);self.assertIn("cpu-clock:u",a);self.assertEqual(a[:3],["sudo","-n","/usr/bin/timeout"]);self.assertEqual(k["timeout"],8);self.assertNotIn("-a",a);self.assertNotIn("sysctl",str(a))
 def test_denied_remains_unavailable_without_extra_attempt(self):
  calls=[]
  def fake(a,**kw):calls.append(a);return SimpleNamespace(returncode=1)
  self.assertEqual(probe("/usr/lib/linux-tools/test/perf",fake)["status"],"unavailable");self.assertEqual(len(calls),1)
 def test_timeout_is_not_permission(self):
  def fake(a,**kw):raise subprocess.TimeoutExpired(a,8)
  self.assertEqual(probe("/usr/lib/linux-tools/test/perf",fake)["reason"],"permission-probe-timeout")
 def test_launch_failure(self):
  def fake(a,**kw):raise OSError()
  self.assertEqual(probe("/usr/lib/linux-tools/test/perf",fake)["status"],"unavailable")
if __name__=="__main__":unittest.main()

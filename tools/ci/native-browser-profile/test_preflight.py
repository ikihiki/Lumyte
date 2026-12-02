import unittest,subprocess
from types import SimpleNamespace
from preflight import probe,inspect,ToolUnavailable,discover_perf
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
class StageTests(unittest.TestCase):
 def test_validation_reason_is_preserved_no_probe(self):
  def trust(path):raise ToolUnavailable("perf-parent-writable-by-group-or-other")
  r=inspect("unused",trust=trust,run=lambda *a,**k:self.fail("must not execute"));self.assertEqual(r["stage"],"tool-validation");self.assertEqual(r["reason"],"perf-parent-writable-by-group-or-other");self.assertFalse(r["probeExecuted"])
 def test_version_error_does_not_claim_permission_denial(self):
  def run(a,**kw):raise OSError()
  r=inspect("unused",trust=lambda p:"/usr/lib/linux-tools/test/perf",run=run);self.assertEqual(r["stage"],"version");self.assertEqual(r["reason"],"perf-version-launch-unavailable");self.assertFalse(r["probeExecuted"]);self.assertIn("perfPath",r)
 def test_probe_status_and_version_both_survive(self):
  calls=[]
  def run(a,**kw):
   calls.append(a)
   return SimpleNamespace(returncode=0,stdout="perf version 6.8.12") if a[-1]=="--version" else SimpleNamespace(returncode=1)
  r=inspect("unused",trust=lambda p:"/usr/lib/linux-tools/test/perf",run=run);self.assertEqual(len(calls),2);self.assertTrue(r["probeExecuted"]);self.assertEqual(r["stage"],"permission-probe");self.assertEqual(r["exitCode"],1);self.assertEqual(r["versionExitCode"],0);self.assertEqual(r["perfVersion"],"perf version 6.8.12")
 def test_version_timeout_keeps_path_and_stage(self):
  def run(a,**kw):raise subprocess.TimeoutExpired(a,3)
  r=inspect("unused",trust=lambda p:"/usr/lib/linux-tools/test/perf",run=run);self.assertEqual(r["reason"],"perf-version-timeout");self.assertFalse(r["probeExecuted"]);self.assertIn("perfPath",r)
class DiscoveryTests(unittest.TestCase):
 def test_official_package_layout_selected_without_any_probe(self):
  calls=[]
  def run(args,**kw):
   calls.append(args)
   return SimpleNamespace(returncode=0,stdout="linux-tools-6.8.0-151"+chr(10)) if "-W" in args else SimpleNamespace(returncode=0,stdout="/usr/lib/linux-tools-6.8.0-151/perf"+chr(10))
  trusted=[]
  def trust(p):trusted.append(p);return p
  self.assertEqual(discover_perf(run,trust),"/usr/lib/linux-tools-6.8.0-151/perf");self.assertEqual(trusted,["/usr/lib/linux-tools-6.8.0-151/perf"]);self.assertTrue(all(a[0]=="dpkg-query" for a in calls))
 def test_untrusted_package_files_never_executed(self):
  def run(args,**kw):return SimpleNamespace(returncode=0,stdout="linux-tools-6.8.0-151"+chr(10)) if "-W" in args else SimpleNamespace(returncode=0,stdout="/home/private/perf"+chr(10)+"/usr/bin/perf"+chr(10))
  with self.assertRaisesRegex(ToolUnavailable,"candidates-missing"):
   discover_perf(run,lambda p:self.fail("unapproved path reached trust"))
 def test_trust_rejection_remains_a_failure(self):
  def run(args,**kw):return SimpleNamespace(returncode=0,stdout="linux-tools-6.8.0-151"+chr(10)) if "-W" in args else SimpleNamespace(returncode=0,stdout="/usr/lib/linux-tools-6.8.0-151/perf"+chr(10))
  def trust(p):raise ToolUnavailable("perf-owner-not-root")
  with self.assertRaisesRegex(ToolUnavailable,"candidates-untrusted"):discover_perf(run,trust)
 def test_inventory_timeout_no_probe(self):
  def run(args,**kw):raise subprocess.TimeoutExpired(args,3)
  with self.assertRaisesRegex(ToolUnavailable,"inventory-timeout"):discover_perf(run,lambda p:p)
if __name__=="__main__":unittest.main()

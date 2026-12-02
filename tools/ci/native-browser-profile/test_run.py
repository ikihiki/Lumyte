import unittest,tempfile,json,copy
from pathlib import Path
from run import stage_recorders,copy_capped,safe_summary,summary_observed,case_environment,should_sequence,public_projection,project_native_fields
class StagingTests(unittest.TestCase):
 def test_raw_native_files_never_exported(self):
  with tempfile.TemporaryDirectory() as t:
   p=Path(t);src=p/"src";d=src/"transitions-sequential-test";d.mkdir(parents=True);(d/"processes.json").write_text("{}");(d/"gpu.perf.data").write_text("PRIVATE-RAW");(d/"native-stack.txt").write_text("PRIVATE-STACK");out=p/"public"
   stage_recorders(src,out);self.assertEqual([x.name for x in out.rglob("*") if x.is_file()],["processes.json"]);self.assertNotIn("PRIVATE",str(list(out.rglob("*"))))
 def test_symlinks_and_oversize_rejected(self):
  with tempfile.TemporaryDirectory() as t:
   p=Path(t);x=p/"x";x.write_text("12345");l=p/"l";l.symlink_to(x);self.assertFalse(copy_capped(l,p/"a",20));self.assertFalse(copy_capped(x,p/"b",4));self.assertFalse((p/"a").exists());self.assertFalse((p/"b").exists())
 def test_unknown_names_not_exported(self):
  with tempfile.TemporaryDirectory() as t:
   p=Path(t);(p/"a").mkdir();(p/"a"/"report.stdout").write_text("PRIVATE");self.assertEqual(stage_recorders(p,p/"out"),[])
class SummaryTests(unittest.TestCase):
 def test_private_or_path_content_rejected(self):
  self.assertFalse(safe_summary({"diagnosticOnly":True,"rawExport":True}));self.assertFalse(safe_summary({"diagnosticOnly":True,"rawExport":False,"rawCommandLine":"SECRET"}));self.assertFalse(safe_summary({"diagnosticOnly":True,"rawExport":False,"report":{"rows":[{"module":"/private/token","symbolHash":"0"*16,"samples":1}]}}))
 def test_no_samples_not_success(self):
  self.assertFalse(summary_observed({"diagnosticOnly":True,"rawExport":False}));self.assertFalse(summary_observed(None))
 def test_sampled_unknown_coverage_is_observed_not_proven_root_cause(self):
  r=json.loads((Path(__file__).parent/"collector/public-summary.fixture.json").read_text());self.assertTrue(safe_summary(r));self.assertTrue(summary_observed(r))
 def test_nested_private_payloads_absent_from_both_public_routes(self):
  fixture=json.loads((Path(__file__).parent/"collector/public-summary.fixture.json").read_text())
  for path in (("report",),("window",),("ownedGpu",),("captureExit",)):
   r=copy.deepcopy(fixture);target=r
   for part in path:target=target[part]
   target["rawStack"]="/private/SECRET";projected,valid=public_projection(r);self.assertFalse(valid);self.assertNotIn("SECRET",json.dumps(projected));self.assertNotIn("SECRET",json.dumps(project_native_fields({"nativeDiagnostic":r})))
 def test_nonallowlisted_symbol_is_reconstructed_as_rejected(self):
  r=json.loads((Path(__file__).parent/"collector/public-summary.fixture.json").read_text());r["report"]["rows"][0]["symbol"]="SECRET";p,valid=public_projection(r);self.assertFalse(valid);self.assertNotIn("SECRET",json.dumps(p))
 def test_processes_json_public_path_uses_same_codec(self):
  with tempfile.TemporaryDirectory() as t:
   p=Path(t);d=p/"src"/"transitions-sequential-test";d.mkdir(parents=True);(d/"processes.json").write_text(json.dumps({"nativeDiagnostic":{"diagnosticOnly":True,"rawExport":False,"report":{"rawStack":"/private/SECRET","rows":[]}}}));stage_recorders(p/"src",p/"out");text=(p/"out"/"recorders"/d.name/"processes.json").read_text();self.assertNotIn("SECRET",text);self.assertIn("public-schema-rejected",text)

class StrictEnvironmentTests(unittest.TestCase):
 def test_inherited_waivers_removed_from_both_cases(self):
  source={"LUMYTE_ALLOW_KNOWN_BROWSER_TIMEOUT":"1","LUMYTE_QUARANTINE_CONNECTED_PNG_TIMEOUT":"1","LUMYTE_BROWSER_PERF":"/trusted/perf","LUMYTE_BROWSER_NATIVE_SUMMARY_ROOT":"/tmp/summary"}
  for profiled in (False,True):
   e=case_environment(source,profiled);self.assertNotIn("LUMYTE_ALLOW_KNOWN_BROWSER_TIMEOUT",e);self.assertNotIn("LUMYTE_QUARANTINE_CONNECTED_PNG_TIMEOUT",e)
  self.assertNotIn("LUMYTE_BROWSER_PERF",case_environment(source));self.assertEqual(case_environment(source,True)["LUMYTE_BROWSER_NATIVE_DIAGNOSTIC"],"1")
 def test_exit_zero_without_strict_pass_does_not_start_seq(self):
  self.assertFalse(should_sequence({"exitCode":0,"actualPass":False}));self.assertFalse(should_sequence({"exitCode":0}));self.assertTrue(should_sequence({"exitCode":0,"actualPass":True}))
if __name__=="__main__":unittest.main()

import hashlib,unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[3]
IMPORT='import { installBrowserDrawTrace } from "../../tools/graphics/browser-draw-trace.mjs";'+chr(10)
BLOCK='''    if (process.env.LUMYTE_BROWSER_DRAW_TRACE === "1") {
        if (!traceCapture && !traceGpu) await command("Runtime.addBinding", { name: captureDiagnosticBinding });
        await command("Page.enable");
        await command("Page.addScriptToEvaluateOnNewDocument", { source: QUOTE(EXPR)();QUOTE });
    }
'''.replace('QUOTE',chr(96)).replace('EXPR','DOLLAR{installBrowserDrawTrace.toString()}').replace('DOLLAR',chr(36))
class ScopeTests(unittest.TestCase):
 def test_only_diagnostic_install_changes_original_verifier(self):
  value=(ROOT/'samples/Lumyte.UI.Transitions.Browser.Sample/verify-browser.mjs').read_text();self.assertEqual(value.count(IMPORT),1);self.assertEqual(value.count(BLOCK),1)
  original=value.replace(IMPORT,'',1).replace(BLOCK,'',1)
  self.assertEqual(hashlib.sha256(original.encode()).hexdigest(),'440113d73475d867072604d1f6cbf2cd1f6fe2c623758d239716639ab4636b02')
 def test_one_job_exact_branch_no_sampler(self):
  wf=(ROOT/'.github/workflows/browser-draw-records.yml').read_text();self.assertIn('branches: [diag/browser-draw-records-20261202]',wf);self.assertIn('timeout-minutes: 20',wf)
  for word in ('sudo','perf stat','perf record','sysctl','setcap','continue-on-error','workflow_dispatch'):self.assertNotIn(word,wf)
  self.assertIn('browser-draw-records/public/',wf);self.assertIn('15504219729',wf)
if __name__=='__main__':unittest.main()

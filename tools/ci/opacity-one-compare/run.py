"""Predeclared fresh-profile cases, serial normal A/B, sequential A/B/B/A, same-content A/B."""
import argparse,hashlib,json,os,subprocess,time,platform
from pathlib import Path
PLAN=[('normal-A','A',[]),('normal-B','B',[]),('seq-A1','A',['--sequential']),('seq-B1','B',['--sequential']),('seq-B2','B',['--sequential']),('seq-A2','A',['--sequential']),('same-A','A',['--same-content']),('same-B','B',['--same-content'])]
def env(source,capture):
 e=dict(source)
 for key in ('LUMYTE_ALLOW_KNOWN_BROWSER_TIMEOUT','LUMYTE_QUARANTINE_CONNECTED_PNG_TIMEOUT','LUMYTE_BROWSER_PERF','LUMYTE_BROWSER_NATIVE_DIAGNOSTIC','LUMYTE_BROWSER_NATIVE_SUMMARY_ROOT','LUMYTE_BROWSER_DRAW_TRACE','LUMYTE_BROWSER_CPU_THROTTLE'):e.pop(key,None)
 e.update(LUMYTE_REQUIRE_SOFTWARE_WEBGPU='1',LUMYTE_COMPARE_CAPTURE_DIR=str(capture));return e

def seal(root):
 return {str(p.relative_to(root)):hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(root.rglob('*')) if p.is_file()}

def main():
 p=argparse.ArgumentParser(description=__doc__);p.add_argument('baseline',type=Path);p.add_argument('candidate',type=Path);p.add_argument('output',type=Path);a=p.parse_args();a.output.mkdir(mode=0o700,parents=True,exist_ok=False)
 roots={'A':a.baseline.resolve(),'B':a.candidate.resolve()};seals={k:seal(v) for k,v in roots.items()};statuses=[]
 chrome=Path(os.environ['CHROME']).resolve();cpu=Path('/proc/cpuinfo').read_text() if Path('/proc/cpuinfo').is_file() else '';models=sorted({line.split(':',1)[1].strip() for line in cpu.splitlines() if line.startswith('model name')})
 host=dict(kernel=platform.release(),architecture=platform.machine(),cpuModels=models,logicalCpuCount=os.cpu_count(),nodeVersion=subprocess.check_output(['node','--version'],text=True).strip(),chromeVersion=subprocess.check_output([str(chrome),'--version'],text=True).strip(),chromeSha256=hashlib.sha256(chrome.read_bytes()).hexdigest())
 with (a.output/'host.json').open('x') as f:json.dump(host,f,indent=2)
 verifier=Path('samples/Lumyte.UI.Transitions.Browser.Sample/verify-browser.mjs').resolve()
 with (a.output/'seals.json').open('x') as f:json.dump(seals,f,sort_keys=True)
 for name,variant,options in PLAN:
  directory=a.output/name;directory.mkdir();captures=directory/'captures';start=time.monotonic();code=None;timeout=False
  if seal(roots[variant])!=seals[variant]:raise ValueError('publication-mutated')
  with (directory/'verifier.log').open('xb') as log:
   try:code=subprocess.run(['node',str(verifier),str(roots[variant]),*options],env=env(os.environ,captures),stdin=subprocess.DEVNULL,stdout=log,stderr=subprocess.STDOUT,timeout=420,check=False).returncode
   except subprocess.TimeoutExpired:code=124;timeout=True
  text=(directory/'verifier.log').read_text(errors='replace');passed=code==0 and not timeout and 'UI transitions WebGPU passed:' in text and 'Software WebGPU verified:' in text
  statuses.append(dict(id=name,variant=variant,exitCode=code,outerTimeout=timeout,actualPass=passed,elapsedWallSeconds=time.monotonic()-start,deadlineUnchanged=True))
  with (a.output/'cases.json').open('w') as f:json.dump(statuses,f,indent=2)
  if name=='normal-B' and not all(x['actualPass'] for x in statuses):break
 for k,r in roots.items():
  if seal(r)!=seals[k]:raise ValueError('publication-mutated-after')
 result=subprocess.run(['node','tools/ci/opacity-one-compare/analyze.mjs',str(a.output)],stdout=subprocess.PIPE,stderr=subprocess.PIPE,check=False)
 with (a.output/'comparison.json').open('xb') as f:f.write(result.stdout)
 if result.returncode:return result.returncode
 return 0 if json.loads(result.stdout)['qualified'] else 1
if __name__=='__main__':raise SystemExit(main())

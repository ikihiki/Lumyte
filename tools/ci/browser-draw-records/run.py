"""Original normal then one sequential draw-observer case; no native sampler."""
import argparse,importlib.util,json,os,subprocess
from pathlib import Path
BASE=Path(__file__).resolve().parents[1]/'native-browser-profile'/'run.py'
spec=importlib.util.spec_from_file_location('existing_case_stager',BASE);helper=importlib.util.module_from_spec(spec);spec.loader.exec_module(helper)

def environment(source,draw=False):
    result=helper.case_environment(source,False)
    for key in ('LUMYTE_BROWSER_DRAW_TRACE','LUMYTE_BROWSER_PERF','LUMYTE_BROWSER_NATIVE_DIAGNOSTIC','LUMYTE_BROWSER_NATIVE_SUMMARY_ROOT'):result.pop(key,None)
    if draw:result['LUMYTE_BROWSER_DRAW_TRACE']='1'
    return result

def observe_manifests(output):
    manifests=[];observed=0;requests=0
    for p in sorted((output/'recorders').glob('*sequential*/manifest.json')):
        value=json.loads(p.read_text());records=value.get('records',[])
        for row in records:
            if row.get('kind')=='png-start' and row.get('pngIndex')==19:requests+=1
            d=row.get('diagnostic',{})
            if row.get('pngIndex')==19 and d.get('source')=='draw' and d.get('kind')=='submit':
                for command in d.get('commandBuffers',[]):
                    if any(x.get('method') in ('draw','drawIndexed','drawIndirect','drawIndexedIndirect','dispatchWorkgroups','dispatchWorkgroupsIndirect','executeBundles') for x in command.get('rows',[])):observed+=1
        manifests.append(str(p.relative_to(output)))
    return {'png19StartRecords':requests,'png19SubmitPartsWithOperations':observed,'manifests':manifests,'frameAssociation':'UNKNOWN-until-explicit-correlation','shaderIdentity':'module-id-and-hash-not-source-name','deviceBoundsAndPaintClosure':'not-observed-no-buffer-memory-read'}

def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('payload',type=Path);p.add_argument('output',type=Path);a=p.parse_args()
    a.output.mkdir(parents=True,exist_ok=True);private=a.output.parent/'case-logs';private.mkdir(mode=0o700)
    verifier=Path('samples/Lumyte.UI.Transitions.Browser.Sample/verify-browser.mjs').resolve();statuses=[];files=[];observed={}
    try:
        statuses.append(helper.case('normal',['node',str(verifier),str(a.payload.resolve())],environment(os.environ),private))
        if helper.should_sequence(statuses[-1]):statuses.append(helper.case('sequential',['node',str(verifier),str(a.payload.resolve()),'--sequential'],environment(os.environ,True),private))
    finally:
        files=helper.stage_recorders(Path('artifacts/test-results/browser-flight-recorder'),a.output)
        for name in ('normal','sequential'):
            src=private/(name+'.log')
            if src.exists():helper.copy_capped(src,a.output/(name+'.log'),8*1024*1024)
        observed=observe_manifests(a.output)
        report={'originalStatuses':statuses,'drawEvidence':observed,'safeRecorderFiles':files,'nativeSamplerRequested':False,'bufferContentsRead':False,'rawShaderExported':False,'notNormalPrebuiltConsumer':True,'observationNotFailureProof':True}
        with (a.output/'verdict.json').open('x') as f:json.dump(report,f,indent=2)
    if len(statuses)!=2 or not all(x['actualPass'] for x in statuses):return 1
    return 0 if observed['png19StartRecords']==1 and observed['png19SubmitPartsWithOperations']>0 else 78
if __name__=='__main__':raise SystemExit(main())

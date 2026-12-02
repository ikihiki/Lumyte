"""One original normal case, then one PNG19-profiled sequential case; no retry."""
import argparse,datetime,json,os,re,shutil,subprocess,time
from pathlib import Path
ALLOWED={"manifest.json":2*1024*1024,"processes.json":8*1024*1024,"trace.json.gz":16*1024*1024}

def copy_capped(source,dest,cap):
    if source.is_symlink() or not source.is_file() or source.stat().st_size>cap:return False
    dest.parent.mkdir(parents=True,exist_ok=True)
    with source.open("rb") as src,dest.open("xb") as out:
        remaining=cap
        while remaining:
            block=src.read(min(65536,remaining))
            if not block:break
            out.write(block);remaining-=len(block)
        if src.read(1):
            out.close();dest.unlink();return False
    return True

def stage_recorders(root,out):
    copied=[]
    for name,cap in ALLOWED.items():
        for p in sorted(root.glob("*/"+name)) if root.is_dir() else []:
            if not re.fullmatch(r"[A-Za-z0-9_-]{1,200}",p.parent.name) or p.parent.is_symlink():continue
            dest=out/"recorders"/p.parent.name/name
            if (stage_json(p,dest,cap) if name.endswith(".json") else copy_capped(p,dest,cap)):copied.append(str(dest.relative_to(out)))
    return copied

def case(name,args,env,root,run=subprocess.run):
    log=root/(name+".log");begin=time.monotonic_ns();utc=datetime.datetime.now(datetime.timezone.utc).isoformat();code=None;timeout=False
    with log.open("xb") as f:
        try:code=run(args,stdin=subprocess.DEVNULL,stdout=f,stderr=subprocess.STDOUT,env=env,timeout=420,check=False).returncode
        except subprocess.TimeoutExpired:timeout=True;code=124
        except OSError:code=127
    size=log.stat().st_size
    with log.open("rb") as source:
        source.seek(max(0,size-1024*1024));text=source.read(1024*1024).decode("utf8","replace")
    allowance=bool(re.search(r"quarantin|ignor(?:ed|ing).*timeout|known.*timeout.*(?:allow|ignor)",text,re.I))
    passed=code==0 and not timeout and not allowance and "UI transitions WebGPU passed:" in text
    return {"name":name,"exitCode":code,"outerTimeout":timeout,"startedUTC":utc,"monotonicStart_ns":str(begin),"monotonicEnd_ns":str(time.monotonic_ns()),"actualPass":passed,"allowance":allowance,"logBytes":size,"originalApplicationDeadlineUnchanged":True}

CODEC=Path(__file__).resolve().parent/"collector/public-summary.mjs"

def public_projection(value):
    try:
        encoded=json.dumps(value,separators=(",",":")).encode()
        if len(encoded)>1024*1024:return None,False
        result=subprocess.run(["node",str(CODEC),"--check"],input=encoded,stdout=subprocess.PIPE,stderr=subprocess.DEVNULL,timeout=5,check=False)
        if len(result.stdout)>1024*1024 or result.returncode not in (0,1):return None,False
        projected=json.loads(result.stdout)
        if not isinstance(projected,dict):return None,False
        return projected,result.returncode==0
    except (OSError,ValueError,subprocess.TimeoutExpired):return None,False

def safe_summary(value):
    _,valid=public_projection(value)
    return valid

def summary_observed(value):
    projected,valid=public_projection(value)
    return valid and projected.get("samplesObserved") is True and projected.get("report",{}).get("status")=="parsed" and type(projected["report"].get("samples")) is int and projected["report"]["samples"]>0

def project_native_fields(value):
    if isinstance(value,list):return [project_native_fields(x) for x in value]
    if not isinstance(value,dict):return value
    result={}
    for key,item in value.items():
        if key=="nativeDiagnostic":
            projected,_=public_projection(item)
            if projected is not None:result[key]=projected
            else:result["nativeDiagnosticSuppressed"]=True
        else:result[key]=project_native_fields(item)
    return result

def stage_json(source,dest,cap):
    if source.is_symlink() or not source.is_file() or source.stat().st_size>cap:return False
    try:
        with source.open("rb") as f:data=f.read(cap+1)
        if len(data)>cap:return False
        value=project_native_fields(json.loads(data))
        data=json.dumps(value,separators=(",",":")).encode()
        if len(data)>cap:return False
        dest.parent.mkdir(parents=True,exist_ok=True)
        with dest.open("xb") as out:out.write(data)
        return True
    except (OSError,ValueError):return False

def case_environment(environment,profiled=False):
    env=dict(environment)
    for key in ("LUMYTE_ALLOW_KNOWN_BROWSER_TIMEOUT","LUMYTE_QUARANTINE_CONNECTED_PNG_TIMEOUT","LUMYTE_BROWSER_PERF","LUMYTE_BROWSER_NATIVE_DIAGNOSTIC","LUMYTE_BROWSER_NATIVE_SUMMARY_ROOT"):env.pop(key,None)
    env.update(LUMYTE_REQUIRE_SOFTWARE_WEBGPU="1",LUMYTE_BROWSER_FLIGHT_RECORDER="1",LUMYTE_BROWSER_HOST_EVIDENCE="1")
    if profiled:env.update(LUMYTE_BROWSER_PERF=environment["LUMYTE_BROWSER_PERF"],LUMYTE_BROWSER_NATIVE_DIAGNOSTIC="1",LUMYTE_BROWSER_NATIVE_SUMMARY_ROOT=environment["LUMYTE_BROWSER_NATIVE_SUMMARY_ROOT"],DEBUGINFOD_URLS="")
    return env

def should_sequence(status):
    return status.get("actualPass") is True

def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument("payload",type=Path);p.add_argument("output",type=Path);a=p.parse_args()
    a.output.mkdir(parents=True,exist_ok=True);private=a.output.parent/"case-logs";private.mkdir(mode=0o700)
    verifier=Path("samples/Lumyte.UI.Transitions.Browser.Sample/verify-browser.mjs").resolve();payload=a.payload.resolve();env=dict(os.environ)
    env=case_environment(os.environ);perf=os.environ.get("LUMYTE_BROWSER_PERF")
    statuses=[];summary=None
    try:
        statuses.append(case("normal",["node",str(verifier),str(payload)],env,private))
        if should_sequence(statuses[-1]):
            if not perf:raise ValueError("preflight-perf-path-missing")
            seq=case_environment(os.environ,profiled=True)
            statuses.append(case("sequential",["node",str(verifier),str(payload),"--sequential"],seq,private))
    finally:
        files=stage_recorders(Path("artifacts/test-results/browser-flight-recorder"),a.output)
        for name in ("normal","sequential"):
            source=private/(name+".log")
            if source.exists():copy_capped(source,a.output/(name+".log"),8*1024*1024)
        source=Path(os.environ["LUMYTE_BROWSER_NATIVE_SUMMARY_ROOT"])/"native-profile-summary.json"
        if source.is_file() and not source.is_symlink() and source.stat().st_size<=1024*1024:
            try:candidate=json.loads(source.read_text())
            except (OSError,ValueError):candidate=None
            projected,_=public_projection(candidate)
            if projected is not None:
                summary=projected
                with (a.output/source.name).open("x") as f:json.dump(projected,f,separators=(",",":"))
        report={"originalStatuses":statuses,"summaryPresent":summary is not None,"summaryStatus":summary.get("status") if isinstance(summary,dict) else None,"safeRecorderFiles":files,"rawNativeProfileExported":False,"notNormalPrebuiltConsumer":True,"observationNotFailureProof":True}
        with (a.output/"verdict.json").open("x") as f:json.dump(report,f,indent=2)
    if not statuses or not all(x["actualPass"] for x in statuses) or len(statuses)!=2:return 1
    return 0 if summary_observed(summary) else 78
if __name__=="__main__":raise SystemExit(main())

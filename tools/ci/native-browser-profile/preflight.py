"""CI-only bounded probe. Failure stages are explicit; no policy changes."""
import argparse,json,os,re,stat,subprocess
from pathlib import Path
BRANCH="refs/heads/diag/browser-native-profile-20261202"

class ToolUnavailable(ValueError):pass

def trusted_perf(path):
    if not path:raise ToolUnavailable("perf-candidate-empty")
    try:p=Path(path).resolve(strict=True);s=p.stat()
    except OSError:raise ToolUnavailable("perf-candidate-missing-or-inaccessible") from None
    if not (str(p).startswith("/usr/lib/linux-tools/") or str(p).startswith("/usr/lib/linux-tools-")) or p.name!="perf":raise ToolUnavailable("perf-canonical-path-rejected")
    if not stat.S_ISREG(s.st_mode):raise ToolUnavailable("perf-not-regular")
    if s.st_uid!=0:raise ToolUnavailable("perf-owner-not-root")
    if s.st_mode&0o022:raise ToolUnavailable("perf-writable-by-group-or-other")
    if not os.access(p,os.X_OK):raise ToolUnavailable("perf-not-executable")
    for parent in p.parents:
        try:q=parent.stat()
        except OSError:raise ToolUnavailable("perf-parent-inaccessible") from None
        if not stat.S_ISDIR(q.st_mode):raise ToolUnavailable("perf-parent-not-directory")
        if q.st_uid!=0:raise ToolUnavailable("perf-parent-owner-not-root")
        if q.st_mode&0o022:raise ToolUnavailable("perf-parent-writable-by-group-or-other")
    return str(p)

def discover_perf(run=subprocess.run,trust=trusted_perf):
    """Read package inventories only. Keep every original trust requirement."""
    try:
        inventory=run(["dpkg-query","-W","-f="+"$"+"{binary:Package}"+chr(10),"linux-tools-[0-9]*"],capture_output=True,text=True,timeout=3,check=False)
        if inventory.returncode!=0 or len(inventory.stdout)>65536:raise ToolUnavailable("perf-package-inventory-unavailable")
        packages=sorted(set(inventory.stdout.splitlines()))
        if not packages or len(packages)>32 or any(not re.fullmatch(r"linux-tools-[0-9][A-Za-z0-9.+~:-]{0,100}",p) for p in packages):raise ToolUnavailable("perf-package-inventory-invalid")
        candidates=set()
        for package in packages:
            files=run(["dpkg-query","-L",package],capture_output=True,text=True,timeout=3,check=False)
            if files.returncode!=0 or len(files.stdout)>65536:continue
            for path in files.stdout.splitlines():
                if re.fullmatch(r"/usr/lib/linux-tools-[A-Za-z0-9.+~:-]{1,120}/perf",path):candidates.add(path)
        if not candidates or len(candidates)>32:raise ToolUnavailable("perf-package-candidates-missing-or-excess")
        for candidate in sorted(candidates):
            try:return trust(candidate)
            except (OSError,ValueError):continue
        raise ToolUnavailable("perf-package-candidates-untrusted")
    except subprocess.TimeoutExpired:raise ToolUnavailable("perf-package-inventory-timeout") from None
    except OSError:raise ToolUnavailable("perf-package-query-unavailable") from None

def probe(perf,run=subprocess.run):
    command=["sudo","-n","/usr/bin/timeout","--signal=TERM","--kill-after=1s","5s",perf,"stat","-e","cpu-clock:u","--","/usr/bin/true"]
    try:
        r=run(command,stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,stderr=subprocess.PIPE,timeout=8,check=False)
        return {"status":"available" if r.returncode==0 else "unavailable","exitCode":r.returncode,"reason":None if r.returncode==0 else "sudo-or-perf-permission-probe-failed","scope":"self-spawned-true-only","wallLimitSeconds":5,"noPolicyChanges":True}
    except subprocess.TimeoutExpired:return {"status":"unavailable","exitCode":None,"reason":"permission-probe-timeout","scope":"self-spawned-true-only","noPolicyChanges":True}
    except OSError:return {"status":"unavailable","exitCode":None,"reason":"permission-probe-launch-unavailable","scope":"self-spawned-true-only","noPolicyChanges":True}

def inspect(perf,trust=trusted_perf,run=subprocess.run):
    result={"status":"unavailable","stage":"tool-validation","probeExecuted":False,"noPolicyChanges":True}
    try:binary=trust(perf)
    except ToolUnavailable as e:return dict(result,reason=str(e))
    except (OSError,ValueError):return dict(result,reason="tool-validation-unavailable")
    result["perfPath"]=binary;result["stage"]="version"
    try:r=run([binary,"--version"],capture_output=True,text=True,timeout=3,check=False)
    except subprocess.TimeoutExpired:return dict(result,reason="perf-version-timeout")
    except OSError:return dict(result,reason="perf-version-launch-unavailable")
    result["versionExitCode"]=r.returncode
    if r.returncode!=0:return dict(result,reason="perf-version-nonzero")
    version=r.stdout.strip()
    if not re.fullmatch(r"perf version [A-Za-z0-9._+~:-]{1,100}",version):return dict(result,reason="perf-version-output-unrecognized")
    result["perfVersion"]=version;result["stage"]="permission-probe";result["probeExecuted"]=True
    result.update(probe(binary,run));return result

def main():
    a=argparse.ArgumentParser(description=__doc__);a.add_argument("perf");a.add_argument("report",type=Path);v=a.parse_args()
    result={"status":"unavailable","stage":"context","reason":"not-authorized-ci-context","probeExecuted":False,"noPolicyChanges":True}
    if os.environ.get("GITHUB_ACTIONS")=="true" and os.environ.get("GITHUB_REPOSITORY")=="ikihiki/Lumyte" and os.environ.get("GITHUB_REF")==BRANCH:
        try:
            selected=discover_perf() if v.perf=="@installed" else v.perf
            result=inspect(selected)
        except ToolUnavailable as e:result={"status":"unavailable","stage":"discovery","reason":str(e),"probeExecuted":False,"noPolicyChanges":True}
    try:result["perfEventParanoid"]=Path("/proc/sys/kernel/perf_event_paranoid").read_text().strip()[:32]
    except OSError:result["perfEventParanoid"]=None
    v.report.parent.mkdir(parents=True,exist_ok=True)
    with v.report.open("x") as f:json.dump(result,f,indent=2)
    if result["status"]=="available" and os.environ.get("GITHUB_ENV"):
        with open(os.environ["GITHUB_ENV"],"a") as f:f.write("LUMYTE_BROWSER_PERF="+result["perfPath"]+chr(10))
    print(json.dumps({k:result.get(k) for k in ("status","stage","reason","exitCode","versionExitCode","probeExecuted","scope","noPolicyChanges")}))
    return 0 if result["status"]=="available" else 78
if __name__=="__main__":raise SystemExit(main())

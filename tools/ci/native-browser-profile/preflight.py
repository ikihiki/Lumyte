"""CI-only, bounded permission probe; never changes kernel or privilege policy."""
import argparse,json,os,stat,subprocess
from pathlib import Path
BRANCH="refs/heads/diag/browser-native-profile-20261202"

def trusted_perf(path):
    p=Path(path).resolve(strict=True);s=p.stat()
    if not (str(p).startswith("/usr/lib/linux-tools/") or str(p).startswith("/usr/lib/linux-tools-")) or p.name!="perf" or not stat.S_ISREG(s.st_mode) or s.st_uid!=0 or s.st_mode&0o022 or not os.access(p,os.X_OK):raise ValueError("untrusted-perf-path")
    for parent in p.parents:
        q=parent.stat()
        if not stat.S_ISDIR(q.st_mode) or q.st_uid!=0 or q.st_mode&0o022:raise ValueError("untrusted-perf-parent")
    return str(p)

def probe(perf,run=subprocess.run):
    command=["sudo","-n","/usr/bin/timeout","--signal=TERM","--kill-after=1s","5s",perf,"stat","-e","cpu-clock:u","--","/usr/bin/true"]
    try:
        r=run(command,stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,stderr=subprocess.PIPE,timeout=8,check=False)
        return {"status":"available" if r.returncode==0 else "unavailable","exitCode":r.returncode,"reason":None if r.returncode==0 else "sudo-or-perf-permission-probe-failed","scope":"self-spawned-true-only","wallLimitSeconds":5,"noPolicyChanges":True}
    except subprocess.TimeoutExpired:return {"status":"unavailable","exitCode":None,"reason":"permission-probe-timeout","scope":"self-spawned-true-only","noPolicyChanges":True}
    except OSError:return {"status":"unavailable","exitCode":None,"reason":"permission-probe-launch-unavailable","scope":"self-spawned-true-only","noPolicyChanges":True}

def main():
    a=argparse.ArgumentParser(description=__doc__);a.add_argument("perf");a.add_argument("report",type=Path);v=a.parse_args()
    result={"status":"unavailable","reason":"not-authorized-ci-context","noPolicyChanges":True}
    if os.environ.get("GITHUB_ACTIONS")=="true" and os.environ.get("GITHUB_REPOSITORY")=="ikihiki/Lumyte" and os.environ.get("GITHUB_REF")==BRANCH:
        try:
            binary=trusted_perf(v.perf);result=probe(binary);result["perfPath"]=binary
            result["perfVersion"]=subprocess.run([binary,"--version"],capture_output=True,text=True,timeout=3,check=False).stdout.strip()[:120]
        except (OSError,ValueError,subprocess.TimeoutExpired):result={"status":"unavailable","reason":"trusted-perf-tool-unavailable","noPolicyChanges":True}
    try:result["perfEventParanoid"]=Path("/proc/sys/kernel/perf_event_paranoid").read_text().strip()[:32]
    except OSError:result["perfEventParanoid"]=None
    v.report.parent.mkdir(parents=True,exist_ok=True)
    with v.report.open("x") as f:json.dump(result,f,indent=2)
    if result["status"]=="available" and os.environ.get("GITHUB_ENV"):
        with open(os.environ["GITHUB_ENV"],"a") as f:f.write("LUMYTE_BROWSER_PERF="+result["perfPath"]+chr(10))
    print(json.dumps({k:result.get(k) for k in ("status","reason","exitCode","scope","noPolicyChanges")}))
    return 0 if result["status"]=="available" else 78
if __name__=="__main__":raise SystemExit(main())

import { EventEmitter } from "node:events";
import { createHash } from "node:crypto";
import { readFile } from "node:fs/promises";
import { createNativeDiagnostic } from "./controller.mjs";
const reportText = await readFile(new URL("report.fixture.txt", import.meta.url), "utf8");
const rootHash = createHash("sha256").update(await readFile(new URL("root_launcher.py", import.meta.url))).digest("hex");
export const environment = { LUMYTE_BROWSER_NATIVE_DIAGNOSTIC: "1", LUMYTE_BROWSER_PERF: "/usr/lib/linux-tools/6.8/perf",
 GITHUB_ACTIONS: "true", GITHUB_WORKSPACE: "/workspace", GITHUB_SHA: "a".repeat(40), GITHUB_REPOSITORY: "ikihiki/Lumyte", GITHUB_REF: "refs/heads/diag/browser-native-profile-20261202",
 RUNNER_TEMP: "/runner-temp", LUMYTE_BROWSER_NATIVE_SUMMARY_ROOT: "/runner-temp/summaries", SECRET_TOKEN: "never-export" };
export const flush = () => new Promise(resolve => setImmediate(resolve));
export function fixture(overrides={}) {
 const calls=[], writes=[], removed=[], permissions=[], proofs=[];let at=1000000000n;
 const files={mkdtemp:async()=>"/runner-temp/lumyte-private-native-test",chmod:async(path,mode)=>permissions.push({path,mode}),
  rm:async path=>removed.push(path),mkdir:async()=>{},writeFile:async(path,data,options)=>writes.push({path,data,options}),
  readdir:async()=>["gpu.perf.data"],lstat:async()=>({isFile:()=>true,isSymbolicLink:()=>false,size:128})};
 const launch=(binary,args,options)=>{
  const child=new EventEmitter();child.stdout=new EventEmitter();child.stdin=new EventEmitter();child.stdin.end=text=>{proofs.push(JSON.parse(text));};calls.push({binary,args,options,child});
  if(args.includes("report"))queueMicrotask(()=>{child.stdout.emit("data",Buffer.from(typeof overrides.reportOutput === "function" ? overrides.reportOutput(args) : overrides.reportOutput ?? reportText));child.emit("close",0,null);});
  return child;
 };
 const diagnostic=createNativeDiagnostic({environment,files,launch,validate:async()=>environment.LUMYTE_BROWSER_PERF,
  discover:async()=>({pid:42,startTicks:"123",uid:1001,type:"gpu-process",executable:"/chrome/chrome",mountNamespace:"mnt:[123]",ancestry:[{pid:40,ppid:30,startTicks:"100",executable:"/chrome/chrome"},{pid:42,ppid:40,startTicks:"123",executable:"/chrome/chrome"}]}),digest:async()=>rootHash,verify:async()=>true,nowNs:()=>at,...overrides});
 return {diagnostic,calls,writes,removed,permissions,proofs,files,launch,digest:async()=>rootHash,nowNs:()=>at,setTime:ns=>{at=ns;}};
}

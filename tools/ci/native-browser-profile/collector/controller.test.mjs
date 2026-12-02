import test from "node:test";
import assert from "node:assert/strict";
import { validateTrustedTools } from "./controller.mjs";
import { fixture, flush, environment } from "./fixtures.mjs";
test("PNG19 only, one owned PID, root timeout, no inheritance or raw user stack capture",async()=>{
 const f=fixture();f.diagnostic.nativeCaptureStart({pngIndex:18,requestId:1});await flush();assert.equal(f.calls.length,0);
 f.diagnostic.nativeCaptureStart({pngIndex:19,requestId:119});await flush();assert.equal(f.calls.length,1);
 const call=f.calls[0];assert.equal(call.binary,"/usr/bin/sudo");assert.deepEqual(call.args.slice(0,5),["-n","/usr/bin/timeout","--signal=INT","--kill-after=2s","90s"]);
 assert.equal(f.proofs[0].gpu.pid,42);assert.equal(f.proofs[0].gpu.uid,1001);assert.ok(call.args.at(-1).endsWith("/root_launcher.py"));
 assert.ok(call.args.includes("-I"));assert.ok(call.args.includes("-B"));assert.ok(!call.args.some(x=>x.includes("dwarf")||x.includes("regs")||x==="-a"||x==="--all-cpus"));
 assert.deepEqual(call.options.stdio,["pipe","ignore","ignore"]);assert.equal(call.options.env.DEBUGINFOD_URLS,"");assert.ok(!("SECRET_TOKEN" in call.options.env));
 assert.equal(f.permissions[0].mode,0o700);
 f.setTime(3000000000n);f.diagnostic.nativeCaptureEnd({pngIndex:19});
 f.diagnostic.nativeCaptureStart({pngIndex:19,requestId:120});f.calls[0].child.emit("close",124,null);
 const summary=await f.diagnostic.finish();assert.equal(summary.reason,"capture-time-bound-partial");assert.equal(summary.report.samples,100);assert.equal(summary.status,"unknown");
 assert.equal(f.calls.length,2);const args=f.calls[1].args;assert.equal(args[args.indexOf("--time")+1],"1.000000000,3.000000000");
 assert.equal(f.writes.length,1);assert.equal(f.writes[0].path,"/runner-temp/summaries/native-profile-summary.json");
 assert.ok(!f.writes[0].data.includes("never-export"));assert.ok(!f.writes[0].data.includes("gpu.perf.data"));assert.equal(summary.rawExport,false);
 assert.equal(f.removed.length,1);assert.deepEqual(await f.diagnostic.finish(),summary);assert.equal(f.writes.length,1);
});
test("OFF or non-CI contexts cannot launch privileged commands",async()=>{
 for(const env of [{}, {...environment,GITHUB_ACTIONS:"false"},{...environment,GITHUB_REF:"refs/heads/main"}]){
  const f=fixture({environment:env});f.diagnostic.nativeCaptureStart({pngIndex:19});await flush();
  await f.diagnostic.finish();assert.equal(f.calls.length,0);assert.equal(f.writes.length,0);
 }
});
test("missing GPU or failed fresh identity is UNKNOWN and never launches root",async()=>{
 for(const extra of [{discover:async()=>null},{verify:async()=>false},{verify:async()=>{throw Error("PRIVATE");}}]){
  const f=fixture(extra);f.diagnostic.nativeCaptureStart({pngIndex:19});await flush();f.diagnostic.nativeCaptureEnd({pngIndex:19});
  const r=await f.diagnostic.finish();assert.equal(f.calls.length,0);assert.equal(r.status,"unknown");assert.ok(!JSON.stringify(r).includes("PRIVATE"));
 }
});
test("pending setup resolved after request end/finish never launches, cleans only private spool",async()=>{
 let release;const f=fixture();const files={...f.files,mkdtemp:async()=>new Promise(resolve=>{release=resolve;})};
 const g=fixture({files});g.diagnostic.nativeCaptureStart({pngIndex:19});await flush();
 g.setTime(2000000000n);g.diagnostic.nativeCaptureEnd({pngIndex:19});const result=await g.diagnostic.finish(),frozen=JSON.stringify(result);
 release("/runner-temp/lumyte-private-native-late");await flush();assert.equal(g.calls.length,0);assert.ok(f.removed.includes("/runner-temp/lumyte-private-native-late"));assert.equal(JSON.stringify(result),frozen);
});
test("terminal budget is UNKNOWN; no analysis of live root data and cleanup waits for terminal",async()=>{
 const f=fixture({finishBudgetMs:5});f.diagnostic.nativeCaptureStart({pngIndex:19});await flush();f.setTime(2000000000n);f.diagnostic.nativeCaptureEnd({pngIndex:19});
 const result=await f.diagnostic.finish();assert.equal(result.reason,"terminal-budget");assert.equal(f.calls.length,1);assert.equal(f.removed.length,0);
 const frozen=JSON.stringify(result);f.calls[0].child.emit("close",124,null);await flush();assert.equal(f.removed.length,1);assert.equal(JSON.stringify(result),frozen);
});
test("trusted tool validation rejects writable, non-root, arbitrary paths and parents",async()=>{
 const good={canonical:async p=>p,info:async p=>({uid:0,mode:0o755,isFile:()=>p.endsWith('/perf')||p.endsWith('/sudo')||p.endsWith('/timeout')||p.endsWith('/python3'),isDirectory:()=>true})};
 assert.equal(await validateTrustedTools(environment.LUMYTE_BROWSER_PERF,good),environment.LUMYTE_BROWSER_PERF);
 await assert.rejects(validateTrustedTools('/tmp/perf',good));
 for(const field of [{uid:1001},{mode:0o777}])await assert.rejects(validateTrustedTools(environment.LUMYTE_BROWSER_PERF,{...good,info:async p=>({...await good.info(p),...field})}));
});


test("malformed or oversized raw report is private UNKNOWN, never a successful observation",async()=>{
 for(const reportOutput of ["PRIVATE_RAW_ERROR_TOKEN", "x".repeat(1024*1024+1)]){
  const f=fixture({reportOutput});f.diagnostic.nativeCaptureStart({pngIndex:19});await flush();f.setTime(2000000000n);f.diagnostic.nativeCaptureEnd({pngIndex:19});f.calls[0].child.emit("close",124,null);
  const r=await f.diagnostic.finish();assert.equal(r.samplesObserved,false);assert.equal(r.report.status,"unknown");
  assert.ok(!JSON.stringify(r).includes("PRIVATE_RAW_ERROR"));assert.equal(f.removed.length,1);
 }
});
test("valid explicitly empty rotated segment does not discard earlier PNG19 samples",async()=>{
 const empty=["# Total Lost Samples: 0","# Samples: 0  of event 'cpu-clock:u' (time slices: 1.000000000,2.000000000)","# Overhead;Samples;Shared Object;Symbol"].join(String.fromCharCode(10));
 const {readFile}=await import("node:fs/promises");const data=await readFile(new URL("report.fixture.txt",import.meta.url),"utf8");
 const f=fixture({reportOutput:args=>args.at(-1).endsWith(".2")?empty:data});f.files.readdir=async()=>["gpu.perf.data.1","gpu.perf.data.2"];
 f.diagnostic.nativeCaptureStart({pngIndex:19});await flush();f.setTime(2000000000n);f.diagnostic.nativeCaptureEnd({pngIndex:19});f.calls[0].child.emit("close",124,null);
 const r=await f.diagnostic.finish();assert.equal(r.samplesObserved,true);assert.equal(r.report.samples,100);assert.equal(r.report.segments,2);assert.equal(r.report.moduleTotals[0].samples,70);
});
test("nonregular or oversized private files never reach privileged report analysis",async()=>{
 for(const info of [{size:65*1024*1024,isFile:()=>true,isSymbolicLink:()=>false},{size:128,isFile:()=>false,isSymbolicLink:()=>true}]){
  const f=fixture();f.files.lstat=async()=>info;
  f.diagnostic.nativeCaptureStart({pngIndex:19});await flush();f.setTime(2000000000n);f.diagnostic.nativeCaptureEnd({pngIndex:19});f.calls[0].child.emit("close",124,null);
  const r=await f.diagnostic.finish();assert.equal(r.samplesObserved,false);assert.equal(f.calls.length,1);assert.equal(f.removed.length,1);
 }
});


test("high symbol cardinality keeps module cost while marking function rows partial",async()=>{
 const head=["# Total Lost Samples: 0","# Samples: 257 of event 'cpu-clock:u'","# Overhead;Samples;Shared Object;Symbol"].join(String.fromCharCode(10));
 const rows=Array.from({length:257},(_,i)=>"0.39%;1;libvk_swiftshader.so;[.] 0x"+i.toString(16)).join(String.fromCharCode(10));
 const f=fixture({reportOutput:head+String.fromCharCode(10)+rows});f.diagnostic.nativeCaptureStart({pngIndex:19});await flush();f.setTime(2000000000n);f.diagnostic.nativeCaptureEnd({pngIndex:19});f.calls[0].child.emit("close",124,null);
 const r=await f.diagnostic.finish();assert.equal(r.samplesObserved,true);assert.equal(r.report.rows.length,256);assert.equal(r.report.samples,257);assert.equal(r.report.omittedSamples,1);
 assert.deepEqual(r.report.moduleTotals,[{module:"libvk_swiftshader.so",samples:257}]);assert.equal(r.report.symbolCountsArePartial,true);assert.equal(r.status,"unknown");
});

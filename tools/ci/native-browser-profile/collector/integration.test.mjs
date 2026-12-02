import test from "node:test";
import assert from "node:assert/strict";
import { mkdtemp, readdir, readFile, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { gzipSync } from "node:zlib";
import { createBrowserProcessRecorder } from "../../../graphics/browser-process-recorder.mjs";
import { createBrowserFlightRecorder } from "../../../graphics/browser-flight-recorder.mjs";
import { fixture, flush, environment } from "./fixtures.mjs";
function processFixture(extra={}) {
 const f=fixture();let gpuStart="200",uid=process.getuid?.(),rootStart="100";
 const row=(ppid,id)=>"1 (chrome) "+["S",ppid,0,0,0,0,0,0,0,0,0,12,3,0,0,0,0,4,0,id].join(" ");
 const paths=[];
 const recorder=createBrowserProcessRecorder({browserPid:100,environment,platform:"linux",intervalMs:1000000,
  read:async path=>{
   paths.push(path);if(path==="/proc/100/stat")return row(1,rootStart);
   if(path==="/proc/101/stat")return row(100,gpuStart);if(path==="/proc/102/stat")return row(999,"300");
   if(path.endsWith("/children"))return path.includes("/100/")?"101 102":"";
   if(path.endsWith("/cmdline"))return "chrome --type=gpu-process PRIVATE_ARGS";
   if(path.endsWith("/schedstat"))return "1000 2000 3";
   if(path.endsWith("/status"))return "Uid:"+String.fromCharCode(9)+[uid,uid,uid,uid].join(" ");
   throw Error("fixture missing");
  },list:async path=>path.endsWith("/task")?[path.split("/")[2]]:[],link:async path=>path.endsWith("/exe")?"/chrome/chrome":"mnt:[123]",
  launch:f.launch,nativeDiagnosticOptions:{files:f.files,validate:async()=>environment.LUMYTE_BROWSER_PERF,digest:f.digest,nowNs:f.nowNs},...extra});
 return {...f,recorder,paths,reuseGpu:()=>{gpuStart="201";},wrongUid:()=>{uid=-1;},reuseRoot:()=>{rootStart="101";}};
}
test("real recorder defers root capture to PNG19, validates actual GPU and exports no raw file",{skip:process.getuid?.()===0},async()=>{
 const f=processFixture();const dir=await mkdtemp(join(tmpdir(),"native-public-test-"));
 try{
  await f.recorder.start();assert.equal(f.calls.length,0);
  f.recorder.nativeCaptureStart({pngIndex:19,requestId:119});await flush();assert.equal(f.calls.length,1);
  assert.equal(f.proofs[0].gpu.pid,101);assert.ok(!f.paths.includes("/proc/102/status"));
  f.setTime(3000000000n);f.recorder.nativeCaptureEnd({pngIndex:19});f.calls[0].child.emit("close",124,null);
  const metadata=await f.recorder.finish({retain:true,directory:dir});
  assert.equal(metadata.nativeDiagnostic.samplesObserved,true);assert.equal(metadata.nativeBytes,0);assert.equal(metadata.nativeError,"");assert.equal(metadata.nativeFiles,undefined);
  assert.deepEqual(await readdir(dir),["processes.json"]);const text=await readFile(join(dir,"processes.json"),"utf8");
  assert.ok(!text.includes("gpu.perf.data"));assert.ok(!text.includes("PRIVATE_ARGS"));assert.equal(metadata.nativeDiagnostic.ownedGpu.pid,101);
 }finally{for(const call of f.calls)call.child.emit("close",1,null);await f.recorder.finish();await rm(dir,{recursive:true,force:true});}
});
test("GPU/root reuse or wrong UID cannot become a privileged arbitrary PID attachment",{skip:process.getuid?.()===0},async()=>{
 for(const change of ["reuseGpu","reuseRoot","wrongUid"]){
  const f=processFixture();await f.recorder.start();f.files.chmod=async()=>{f[change]();};
  f.recorder.nativeCaptureStart({pngIndex:19});await flush();
  f.recorder.nativeCaptureEnd({pngIndex:19});for(const call of f.calls)call.child.emit("close",1,null);const result=await f.recorder.finish();
  assert.equal(f.calls.length,0);assert.equal(result.nativeDiagnostic.status,"unknown");
 }
});
test("default normal recorder exposes no diagnostic hooks and performs no privileged launch",async()=>{
 const f=processFixture({environment:{}});await f.recorder.start();assert.equal(f.recorder.nativeCaptureStart,undefined);await f.recorder.finish();assert.equal(f.calls.length,0);
});
test("non-awaiting flight hooks preserve original action order, error object/stack and failed verdict",async()=>{
 for(const kind of ["pending","throw"]){
  const dir=await mkdtemp(join(tmpdir(),"native-flight-test-"));const order=[];let flight;
  try{
   flight=createBrowserFlightRecorder({enabled:true,sample:"transitions",outputRoot:dir,emit:()=>{},budgetMs:100,
    processRecorderFactory:()=>({start:async()=>{},nativeCaptureStart:()=>{order.push("start");if(kind==="throw")throw Error("private");return new Promise(()=>{});},
     nativeCaptureEnd:()=>{order.push("end");throw Error("private");},finish:async()=>({nativeStatus:"diagnostic-unknown",nativeBytes:0})})});
   const send=async method=>{
    if(method==="Tracing.end")queueMicrotask(()=>flight.dispatch({method:"Tracing.tracingComplete",params:{stream:"trace"}}));
    if(method==="IO.read")return {data:gzipSync(JSON.stringify({traceEvents:[]})).toString("base64"),base64Encoded:true,eof:true};return {};
   };
   await flight.arm(send,100);const original=Error("ManagedError: automation deadline expired"),stack=original.stack;
   await assert.rejects(flight.request(119,{pngIndex:19},async()=>{order.push("action");throw original;}),error=>error===original);
   assert.deepEqual(order,["start","action","end"]);assert.equal(original.stack,stack);
   await flight.finish(true);const [subdir]=await readdir(dir);const manifest=JSON.parse(await readFile(join(dir,subdir,"manifest.json")));
   assert.equal(manifest.verdict,"failed");
  }finally{await flight?.finish(true);await rm(dir,{recursive:true,force:true});}
 }
});

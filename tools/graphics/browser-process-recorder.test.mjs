import test from "node:test";
import assert from "node:assert/strict";
import { EventEmitter } from "node:events";
import { createBrowserProcessRecorder, parseProcessStat } from "./browser-process-recorder.mjs";
function fixture({ perf = false, rewritten = false, hanging = false, hostEvidence = false, telemetryRead, linkOverride, hostEvidenceOptions = {}, intervalMs = 1000000, maxSamples = 2 } = {}) {
    let start = "100", gpuStart = "200";
    const row = (parent, id) => "1 (name with ) spaces) " + ["S", parent, 0, 0, 0, 0, 0, 0, 0, 0, 0, 12, 3, 0, 0, 0, 0, 4, 0, id].join(" ");
    const paths = [];
    const read = async path => {
        paths.push(path);
        if (telemetryRead) { const value = await telemetryRead(path); if (value !== undefined) return value; }
        if (path === "/proc/100/stat") return row(1, start);
        if (path === "/proc/101/stat") return row(100, gpuStart);
        if (path === "/proc/102/stat") return row(999, "300");
        if (path.endsWith("/children")) return path.includes("/100/") ? "101 102" : "";
        if (path.endsWith("/cmdline")) return rewritten ? "chrome --type=gpu-process --private-argument=hidden\0" : "chrome\0--type=gpu-process\0do-not-record-private-argument";
        if (path.endsWith("/schedstat")) return "1000 2000 3";
        throw new Error("missing");
    };
    const list = async path => path.endsWith("/task") ? [path.split("/")[2]] : [];
    const children = [], signals = [];
    let groupAlive = hanging;
    const launch = (binary, args, options) => {
        assert.equal(options.detached, true);
        const child = new EventEmitter(); child.stderr = new EventEmitter(); child.exitCode = null; child.signalCode = null;
        child.kill = signal => { child.signalCode = signal; child.emit("exit", null); };
        children.push({ binary, args, child });
        if (hanging) { child.pid = 5678; return child; }
        queueMicrotask(() => { child.stderr.emit("data", Buffer.from("permission denied")); child.exitCode = 1; child.emit("exit", 1); });
        return child;
    };
    const recorder = createBrowserProcessRecorder({ browserPid: 100, platform: "linux", read, list, link: linkOverride ?? (async () => "/chrome"), launch, hostEvidenceOptions,
        environment: { ...(perf ? { LUMYTE_BROWSER_PERF: "/perf" } : {}), ...(hostEvidence ? { LUMYTE_BROWSER_HOST_EVIDENCE: "1" } : {}) }, intervalMs, maxSamples, stopGraceMs: 5,
        signalGroup: (pid, signal) => {
            assert.equal(pid, 5678); signals.push(signal);
            if (signal === "SIGINT") { const child = children[0].child; child.exitCode = 0; child.emit("exit", 0); }
            if (signal === "SIGKILL") groupAlive = false;
        } });
    return { recorder, paths, children, signals, groupAlive: () => groupAlive, reuse() { start = "101"; }, reuseGpu() { gpuStart = "201"; } };
}
test("stat parser handles parentheses and identifies kernel fields", () => {
    const f = parseProcessStat("1 (a ) b) " + ["S", 9, 0, 0, 0, 0, 0, 0, 0, 0, 0, 12, 3, 0, 0, 0, 0, 4, 0, "123"].join(" "));
    assert.equal(f.ppid, 9); assert.equal(f.userTicks, 12); assert.equal(f.startTicks, "123");
});
test("only verified descendants are sampled, history is bounded, raw arguments are not retained", async () => {
    const f = fixture(); await f.recorder.start(); await f.recorder.sample(); await f.recorder.sample();
    const result = await f.recorder.finish();
    assert.equal(result.samples.length, 2); assert.equal(result.dropped, 1);
    assert.deepEqual(result.samples[0].processes.map(x => x.pid), [101]);
    assert.equal(result.samples[0].processes[0].runqueueWaitNs, "2000");
    assert.equal(JSON.stringify(result).includes("private-argument"), false);
    assert.equal(f.paths.includes("/proc/102/cmdline"), false);
    assert.equal(result.nativeStatus, "unavailable-no-configured-tool");
});
test("browser PID reuse stops ownership discovery without following the new process", async () => {
    const f = fixture(); await f.recorder.start(); f.reuse(); await f.recorder.sample();
    const result = await f.recorder.finish(); assert.equal(result.unavailable, "browser-exited-or-pid-reused");
});
test("native sampling is PID-scoped, bounded and reports permission denial", async () => {
    const f = fixture({ perf: true }); await f.recorder.start();
    const result = await f.recorder.finish();
    assert.equal(f.children[0].binary, "timeout");
    assert.deepEqual(f.children[0].args.slice(-2), ["-p", "101"]);
    assert.equal(f.children[0].args.includes("-a"), false);
    assert.equal(result.nativeStatus, "unavailable-permission-or-recording-error");
    assert.equal(result.nativeBytes, 0);
});
test("unsupported platforms leave a truthful unavailable result", async () => {
    const r = createBrowserProcessRecorder({ browserPid: 100, platform: "win32" });
    await r.start(); const result = await r.finish(); assert.equal(result.unavailable, "unsupported-platform-or-pid");
});

test("Chrome rewritten process titles still identify owned GPU processes", async () => {
 const f = fixture({ rewritten: true }); await f.recorder.start(); const result = await f.recorder.finish();
 assert.equal(result.samples[0].processes[0].type, "gpu-process");
 assert.equal(JSON.stringify(result).includes("hidden"), false);
});

test("cleanup kills the entire owned group even when timeout exits before perf", async () => {
 const f = fixture({ perf: true, hanging: true }); await f.recorder.start();
 await f.recorder.finish();
 assert.deepEqual(f.signals, ["SIGINT", "SIGKILL"]);
 assert.equal(f.groupAlive(), false);
});

test("CI perf discovery follows version-directory symlinks", { skip: process.platform !== "linux" }, async () => {
 const { mkdtemp, mkdir, writeFile, symlink, rm, readFile } = await import("node:fs/promises");
 const { tmpdir } = await import("node:os");
 const { join } = await import("node:path");
 const { execFileSync } = await import("node:child_process");
 const root = await mkdtemp(join(tmpdir(), "lumyte-perf-layout-"));
 try {
  const actual = join(root, "linux-tools-version"), links = join(root, "linux-tools");
  await mkdir(actual); await mkdir(links);
  await writeFile(join(actual, "perf"), "#!/bin/sh\nexit 0\n", { mode: 0o700 });
  await symlink(actual, join(links, "version-generic"));
  assert.equal(execFileSync("find", [links, "-type", "f", "-name", "perf", "-executable"], { encoding: "utf8" }), "");
  assert.match(execFileSync("find", ["-L", links, "-type", "f", "-name", "perf", "-executable"], { encoding: "utf8" }), /version-generic\/perf/);
  const workflow = await readFile(new URL("../../.github/workflows/composition.yml", import.meta.url), "utf8");
  assert.match(workflow, /find -L \/usr\/lib\/linux-tools -type f/);
 } finally { await rm(root, { recursive: true, force: true }); }
});

test("opt-in host evidence survives missing public metadata without changing process verdict", async () => {
 const f = fixture({ hostEvidence: true }); await f.recorder.start();
 const result = await f.recorder.finish();
 assert.equal(result.hostEvidence.enabled, true);
 assert.equal(result.samples[0].processes[0].type, 'gpu-process');
 assert.equal(result.nativeStatus, 'unavailable-no-configured-tool');
 assert.equal(JSON.stringify(result).includes('private-argument'), false);
});

const publicTelemetry = path => {
 if (path.endsWith('/cgroup')) return path.includes('/101/') ? '0::/system.slice/hosted-compute-agent.service' : '0::/controller';
 if (path.endsWith('/mountinfo')) return '31 22 0:28 / /sys/fs/cgroup rw - cgroup2 cgroup rw';
 if (path === '/sys/fs/cgroup/cpu.stat') return 'nr_throttled 0';
 if (path === '/sys/fs/cgroup/system.slice/hosted-compute-agent.service/cpu.stat') return 'nr_throttled 17';
};
const noHostHash = { hash: async () => ({ status: 'unknown', value: null, reason: 'fake-no-binary' }) };

test('actual process recorder captures only owned browser/GPU cgroups, off path adds no public reads', async () => {
 const off = fixture(); await off.recorder.start(); const baseline = await off.recorder.finish();
 assert.equal(baseline.hostEvidence, undefined);
 assert.ok(off.paths.every(p => p.startsWith('/proc/100/') || p.startsWith('/proc/101/') || p === '/proc/102/stat'));
 const f = fixture({hostEvidence:true, telemetryRead:publicTelemetry, hostEvidenceOptions:noHostHash});
 await f.recorder.start(); const result = await f.recorder.finish();
 const s = result.samples[0].hostEvidence, gpu = s.processes.find(p => p.identity?.type === 'gpu-process');
 assert.equal(gpu.value.group.resolution.membership, '/system.slice/hosted-compute-agent.service');
 assert.equal(gpu.value.group.resolution.observedPid,101);
 assert.match(s.groups[gpu.value.group.groupId].hierarchy[0].fields['cpu.stat'].value,/17/);
 assert.ok(!f.paths.includes('/proc/102/cgroup'));
});

test('owned GPU PID reuse during cgroup read becomes UNKNOWN, not evidence for reused PID', async () => {
 let f; f = fixture({hostEvidence:true, hostEvidenceOptions:noHostHash, telemetryRead:path=>{
  if(path==='/proc/101/cgroup')f.reuseGpu(); return publicTelemetry(path);
 }});
 await f.recorder.start(); const result=await f.recorder.finish();
 const gpu=result.samples[0].hostEvidence.processes[1];
 assert.equal(gpu.status,'unknown');assert.match(gpu.reason,/identity/);
});

test('different mount namespace fails closed before PID cgroup reads', async () => {
 const f=fixture({hostEvidence:true,telemetryRead:publicTelemetry,hostEvidenceOptions:noHostHash,
 linkOverride:async path=>path==='/proc/101/ns/mnt'?'mnt:[other]':path.endsWith('/ns/mnt')?'mnt:[ours]':'/chrome'});
 await f.recorder.start();const result=await f.recorder.finish();
 assert.equal(result.samples[0].hostEvidence.processes[1].status,'unknown');
 assert.ok(!f.paths.includes('/proc/101/cgroup'));
});

test('opt-in retention uses existing processes.json and total cap; discard writes no new artifacts', async () => {
 const {mkdtemp,readFile,rm,mkdir,readdir}=await import('node:fs/promises');
 const {tmpdir}=await import('node:os');const {join}=await import('node:path');
 const dir=await mkdtemp(join(tmpdir(),'browser-process-evidence-'));
 try{
  const f=fixture({hostEvidence:true,telemetryRead:publicTelemetry,hostEvidenceOptions:noHostHash});
  await f.recorder.start();await f.recorder.finish({retain:true,directory:dir});
  const bytes=await readFile(join(dir,'processes.json'));assert.ok(bytes.length<=8*1024*1024);
  assert.equal(JSON.parse(bytes).hostEvidence.enabled,true);
  const discard=join(dir,'discard');await mkdir(discard);
  const g=fixture({hostEvidence:true,hostEvidenceOptions:noHostHash});await g.recorder.start();await g.recorder.finish({retain:false,directory:discard});
  await g.recorder.finish({retain:false,directory:discard});assert.deepEqual(await readdir(discard),[]);
 }finally{await rm(dir,{recursive:true,force:true});}
});

// Real process-recorder integration through the existing flight retention path.
import { createBrowserFlightRecorder } from './browser-flight-recorder.mjs';
import { gzipSync } from 'node:zlib';
test('host evidence follows failure/slow retention; original error and fast-pass discard stay unchanged', async () => {
 const {mkdtemp,readFile,writeFile,rm,readdir}=await import('node:fs/promises');
 const {tmpdir}=await import('node:os');const {join}=await import('node:path');
 for(const mode of ['failure','slow','fast','export-error']){
  const dir=await mkdtemp(join(tmpdir(),'browser-host-flight-'));
  try{
   const f=fixture({hostEvidence:true,telemetryRead:publicTelemetry,hostEvidenceOptions:noHostHash});
   const scheduled=[];let flight;
   const send=async method=>{
    if(method==='Tracing.end')queueMicrotask(()=>flight.dispatch({method:'Tracing.tracingComplete',params:{stream:'trace'}}));
    if(method==='IO.read')return {data:gzipSync(JSON.stringify({traceEvents:[]})).toString('base64'),base64Encoded:true,eof:true};
    return {};
   };
   flight=createBrowserFlightRecorder({sample:'transitions',enabled:true,outputRoot:dir,emit:()=>{},
    processRecorderFactory:()=>f.recorder,schedule:callback=>{scheduled.push(callback);return callback;},cancel:()=>{}});
   await flight.arm(send,100);
   if(mode==='export-error'){await rm(dir,{recursive:true});await writeFile(dir,'blocked');}
   const failed=mode==='failure'||mode==='export-error';
   const original=new Error('unchanged pixel failure'), stack=original.stack;
   if(failed)await assert.rejects(flight.request(1,{pngIndex:19},async()=>{throw original;}),error=>error===original);
   else await flight.request(1,{pngIndex:19},async()=>{if(mode==='slow')scheduled.at(-1)();return 'ok';});
   await flight.finish(failed);await flight.finish(failed);assert.equal(original.stack,stack);
   if(mode==='export-error'){assert.equal(flight.status,'artifact-write-failed');continue;}
   const dirs=await readdir(dir);
   if(mode==='fast')assert.deepEqual(dirs,[]);
   else{
    assert.equal(dirs.length,1);const manifest=JSON.parse(await readFile(join(dir,dirs[0],'manifest.json')));
    assert.equal(manifest.verdict,mode==='failure'?'failed':'passed');
    const processes=JSON.parse(await readFile(join(dir,dirs[0],'processes.json')));
    assert.equal(processes.hostEvidence.enabled,true);assert.equal(processes.samples[0].hostEvidence.processes[1].identity.type,'gpu-process');
   }
  }finally{await rm(dir,{recursive:true,force:true});}
 }
});


test('finish bounds a pending owned sampler and ignores late sample writes after abort', async () => {
 let hang=false,release,entered;
 const waiting=new Promise(resolve=>{entered=resolve;});
 const f=fixture({hostEvidence:true,hostEvidenceOptions:noHostHash,intervalMs:1,telemetryRead:path=>{
  if(hang&&path==='/proc/101/schedstat'){entered();return new Promise(resolve=>{release=resolve;});}
  return publicTelemetry(path);
 }});
 const keepAlive=setInterval(()=>{},1000);
 await f.recorder.start();hang=true;
 await waiting;const metadata=await f.recorder.finish();clearInterval(keepAlive);
 assert.equal(metadata.hostEvidence.pendingSampler,'unknown-finish-budget');
 const count=metadata.samples.length;hang=false;release('1000 2000 3');
 await new Promise(resolve=>setImmediate(resolve));
 assert.equal(metadata.samples.length,count);
});


test('unavailable owned browser never starts host reads or hashing and remains diagnostic-only', async () => {
 let hashes=0;
 const r=createBrowserProcessRecorder({browserPid:100,platform:'linux',environment:{LUMYTE_BROWSER_HOST_EVIDENCE:'1'},
  read:async()=>{throw Error('denied');},hostEvidenceOptions:{hash:async()=>{hashes++;throw Error('must not hash');}}});
 await r.start();const metadata=await r.finish();
 assert.equal(metadata.unavailable,'browser-proc-unavailable');
 assert.equal(metadata.hostEvidence.status,'unavailable');assert.equal(hashes,0);assert.deepEqual(metadata.samples,[]);
});


test('host telemetry remains a rolling recent tail beyond initial maxSamples', async () => {
 const f=fixture({hostEvidence:true,telemetryRead:publicTelemetry,hostEvidenceOptions:noHostHash});
 await f.recorder.start();
 for(let i=0;i<5;i++)await f.recorder.sample();
 const metadata=await f.recorder.finish();
 assert.equal(metadata.samples.length,2);assert.equal(metadata.dropped,4);
 for(const sample of metadata.samples)assert.equal(sample.hostEvidence.processes[1].identity.type,'gpu-process');
});


test('global retained cap evicts old wide hierarchy samples rather than stopping later collection', async () => {
 const {mkdtemp,readFile,rm}=await import('node:fs/promises');
 const {tmpdir}=await import('node:os');const {join}=await import('node:path');
 const directory=await mkdtemp(join(tmpdir(),'browser-host-wide-'));
 const deep='/'+Array(31).fill('service').join('/'), block='1'.repeat(8192);
 const f=fixture({hostEvidence:true,maxSamples:120,hostEvidenceOptions:noHostHash,telemetryRead:path=>{
  if(path.endsWith('/cgroup'))return path.includes('/101/')?'0::'+deep:'0::/controller';
  if(path.startsWith('/sys/fs/cgroup/'))return block;
  return publicTelemetry(path);
 }});
 try{
  await f.recorder.start();for(let i=0;i<5;i++)await f.recorder.sample();
  const result=await f.recorder.finish({retain:true,directory});
  const bytes=await readFile(join(directory,'processes.json'));
  assert.ok(bytes.length<=8*1024*1024);assert.ok(result.dropped>0);assert.ok(result.samples.length<6);
  assert.equal(result.samples.at(-1).hostEvidence.processes[1].identity.type,'gpu-process');
 }finally{await rm(directory,{recursive:true,force:true});}
});


function deferredNativeFixture({phase,hostEvidence,delayedDiscovery=false}) {
 let entered,release,gpuReads=0,launches=0,discover=!delayedDiscovery,gpuStart="200",cleanupDone;
 const cleaned=new Promise(resolve=>{cleanupDone=resolve;});
 const reached=new Promise(resolve=>{entered=resolve;});
 const held=new Promise(resolve=>{release=resolve;});
 const created=[],removed=[],secured=[];
 const row=(parent,id)=>'1 (chrome) '+['S',parent,0,0,0,0,0,0,0,0,0,12,3,0,0,0,0,4,0,id].join(' ');
 const read=async path=>{
  if(path==='/proc/100/stat')return row(1,'100');
  if(path==='/proc/101/stat'){
   gpuReads++;if(phase==='stat'&&gpuReads===2){entered();await held;}
   return row(100,gpuStart);
  }
  if(path.endsWith('/children'))return discover&&path.includes('/100/')?'101':'';
  if(path.endsWith('/cmdline'))return 'chrome --type=gpu-process';
  if(path.endsWith('/schedstat'))return '1000 2000 3';
  throw Error('missing fixture');
 };
 const recorder=createBrowserProcessRecorder({browserPid:100,platform:'linux',read,
  list:async path=>path.endsWith('/task')?[path.split('/')[2]]:[],link:async()=>'/chrome',intervalMs:delayedDiscovery?1:1000000,
  environment:{LUMYTE_BROWSER_PERF:'/perf',...(hostEvidence?{LUMYTE_BROWSER_HOST_EVIDENCE:'1'}:{})},hostEvidenceOptions:noHostHash,
  spoolCreate:async()=>{if(phase==='fail-create')throw Error('fixture setup');created.push('/fixture/spool');if(phase==='create'){entered();await held;}return '/fixture/spool';},
  spoolChmod:async(path,mode)=>{secured.push(path);assert.equal(mode,0o700);if(phase==='fail-chmod')throw Error('fixture setup');if(phase==='chmod'){entered();await held;}},
  spoolRemove:async path=>{removed.push(path);cleanupDone();},
  launch:()=>{
   launches++;if(phase==='fail-launch')throw Error('fixture launch');const child=new EventEmitter();child.stderr=new EventEmitter();
   child.kill=()=>{};queueMicrotask(()=>child.emit('exit',0));return child;
  }
 });
 return {recorder,reached,release,created,removed,secured,cleaned,enable:()=>{discover=true;},reuseGpu:()=>{gpuStart="201";},launches:()=>launches};
}
for(const hostEvidence of [false,true])for(const phase of ['stat','create','chmod']){
 test('finish during native '+phase+' never launches late or leaks spool (host='+hostEvidence+')',async()=>{
  const f=deferredNativeFixture({phase,hostEvidence});const starting=f.recorder.start();
  await f.reached;
  try{
   await f.recorder.finish();assert.equal(f.launches(),0);
   f.release();await starting;assert.equal(f.launches(),0);
   assert.deepEqual(f.removed,phase==='stat'?[]:['/fixture/spool']);
   if(phase==='create')assert.deepEqual(f.secured,[]);
  }finally{f.release();await starting;await f.recorder.finish();}
 });
}


test('bounded opt-in finish cannot be followed by late native spool publication or launch',async()=>{
 const f=deferredNativeFixture({phase:'create',hostEvidence:true,delayedDiscovery:true});
 const keepAlive=setInterval(()=>{},1000);
 try{
  await f.recorder.start();f.enable();await f.reached;
  const metadata=await f.recorder.finish();
  assert.equal(metadata.hostEvidence.pendingSampler,'unknown-finish-budget');
  const frozen=JSON.stringify(metadata);assert.equal(f.launches(),0);
  f.release();await f.cleaned;await new Promise(resolve=>setImmediate(resolve));
  assert.equal(f.launches(),0);assert.deepEqual(f.removed,['/fixture/spool']);
  assert.equal(JSON.stringify(metadata),frozen);
 }finally{f.release();clearInterval(keepAlive);await f.recorder.finish();}
});

test('native PID startTicks mismatch still rejects attachment before spool creation',async()=>{
 const f=deferredNativeFixture({phase:'stat',hostEvidence:true});const starting=f.recorder.start();
 await f.reached;f.reuseGpu();f.release();await starting;
 const metadata=await f.recorder.finish();
 assert.equal(metadata.nativeStatus,'unavailable-pid-reused');assert.equal(f.launches(),0);assert.deepEqual(f.created,[]);
});

for(const phase of ['fail-create','fail-chmod','fail-launch'])test('native setup '+phase+' leaves no unpublished spool across duplicate finish',async()=>{
 const f=deferredNativeFixture({phase,hostEvidence:true});await f.recorder.start();
 const metadata=await f.recorder.finish();await f.recorder.finish();
 assert.equal(metadata.unavailable,'proc-unavailable');
 assert.notEqual(metadata.nativeStatus,'recording');
 assert.deepEqual(f.removed,phase==='fail-create'?[]:['/fixture/spool']);
 assert.equal(f.launches(),phase==='fail-launch'?1:0);
});

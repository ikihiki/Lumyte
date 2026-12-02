import test from 'node:test';
import assert from 'node:assert/strict';
import { mkdtemp,writeFile,rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { resolveCgroupV2 as resolve,collectCgroup,boundedText,CGROUP_FIELDS,MAX_DEPTH,PROC_BYTES,FIELD_BYTES } from './browser-cgroup.mjs';
const NL=String.fromCharCode(10);
const mount=(root='/',point='/sys/fs/cgroup',type='cgroup2')=>'31 22 0:28 '+root+' '+point+' rw,nosuid,nodev,noexec,relatime - '+type+' cgroup rw';
const service='/system.slice/hosted-compute-agent.service';
const member=p=>'0::'+p+NL;
const known=value=>({status:'known',value,reason:null});
const unknown=reason=>({status:'unknown',value:null,reason});
function fixture(p=service,info=mount(),overrides={}){
 const data={'/proc/self/cgroup':known(member(p)),'/proc/self/mountinfo':known(info),...overrides},reads=[];
 return {reads,read:async(path,cap)=>{reads.push({path,cap});return data[path]??unknown('ENOENT');}};
}
test('actual recorded service membership resolves leaf through mountinfo, leaf-to-root',()=>{
 const r=resolve(member(service),mount());assert.equal(r.status,'resolved');
 assert.equal(r.leaf,'/sys/fs/cgroup'+service);assert.deepEqual(r.ancestors,[r.leaf,'/sys/fs/cgroup/system.slice','/sys/fs/cgroup']);
 assert.equal(r.gpuProcessMembership,'unknown');assert.equal(r.scope,'collector-node-process-only');
});
test('regression: literal root throttle zero cannot mask service throttle nonzero',async()=>{
 const f=fixture(service,mount(),{'/sys/fs/cgroup/cpu.stat':known('nr_throttled 0'+NL),['/sys/fs/cgroup'+service+'/cpu.stat']:known('nr_throttled 17'+NL+'throttled_usec 4500'+NL),['/sys/fs/cgroup'+service+'/cpu.max']:known('200000 100000'+NL)});
 const c=await collectCgroup(f);
 // This is exactly the old root-only read; it misses the service's nonzero fixture.
 assert.equal(c.root.fields['cpu.stat'].value,'nr_throttled 0'+NL);
 assert.match(c.hierarchy[0].fields['cpu.stat'].value,/nr_throttled 17/);
 assert.equal(c.hierarchy[0].fields['cpu.max'].value,'200000 100000'+NL);
 assert.equal(c.effectiveCpuCapacity,'unknown-not-derived');
 assert.equal(f.reads.length,2+(1+3)*CGROUP_FIELDS.length);
});
test('delegated mount strips only matching whole-component root',()=>{
 const r=resolve(member('/delegated/a/job'),mount('/delegated/a','/run/cgroup'));
 assert.equal(r.leaf,'/run/cgroup/job');assert.deepEqual(r.ancestors,['/run/cgroup/job','/run/cgroup']);
 assert.equal(resolve(member('/delegated/ab/job'),mount('/delegated/a')).status,'unknown');
});
test('namespace root membership maps to delegated mount without inventing ancestors outside namespace',()=>{
 const r=resolve(member('/'),mount('/delegated/a','/run/cgroup'));assert.equal(r.status,'resolved');
 assert.equal(r.mapping,'namespace-root-membership');assert.deepEqual(r.ancestors,['/run/cgroup']);
 assert.equal(resolve(member('/job'),mount('/delegated/a')).reason,'unmappable-cgroup2-membership');
});
test('root membership on root mount is supported',()=>{
 const r=resolve(member('/'),mount());assert.equal(r.status,'resolved');assert.deepEqual(r.ancestors,['/sys/fs/cgroup']);
});
test('safe mountinfo octal escapes decode without path escape',()=>{
 const bs=String.fromCharCode(92);
 for(const [escape,value] of [['040',' '],['011',String.fromCharCode(9)],['012',NL],['134',bs]]){
  const r=resolve(member('/job'),mount('/','/run/cg'+bs+escape+'group'));assert.equal(r.status,'resolved');assert.equal(r.leaf,'/run/cg'+value+'group/job');
 }
});
test('malformed escapes, traversal, NUL, doubled and relative paths fail closed',()=>{
 for(const p of ['/../etc','/a/../../etc','/a/./b','/a//b','a','/a/','/a'+String.fromCharCode(0),'/a'+String.fromCharCode(92)+'b'])assert.equal(resolve(member(p),mount()).status,'unknown',p);
 for(const [root,point]of [['/../','/cg'],['/','relative'],['/','/run/../etc'],['/','/a//b'],['/','/cg'+String.fromCharCode(92)+'057escape']])assert.equal(resolve(member('/a'),mount(root,point)).status,'unknown');
});
test('v1, missing proc, ambiguous mounts and duplicate unified entries are UNKNOWN',()=>{
 assert.equal(resolve('4:cpu:/x'+NL,mount('/','/cg','cgroup')).reason,'unsupported-or-v1');
 assert.equal(resolve(null,mount()).reason,'proc-metadata-unavailable');
 assert.equal(resolve(member('/a'),mount()+NL+mount('/','/other')).reason,'ambiguous-cgroup2-mount');
 assert.equal(resolve(member('/a')+member('/b'),mount()).reason,'ambiguous-membership');
 assert.equal(resolve(member('/a'),'broken').reason,'malformed-mountinfo');
});
test('ancestor boundary allows 32 entries, rejects 33 without partial hierarchy',()=>{
 const p=n=>'/'+Array(n).fill('a').join('/');
 assert.equal(resolve(member(p(MAX_DEPTH-1)),mount()).ancestors.length,MAX_DEPTH);
 const r=resolve(member(p(MAX_DEPTH)),mount());assert.equal(r.status,'unknown');assert.equal(r.reason,'ancestor-depth-cap');assert.deepEqual(r.ancestors,[]);
});
test('proc metadata byte and line caps reject before directory reads',()=>{
 assert.equal(resolve('x'.repeat(PROC_BYTES+1),mount()).reason,'proc-byte-cap');
 assert.equal(resolve(member('/'),mount()+NL+Array(4097).fill('line').join(NL)).reason,'mount-line-cap');
 assert.equal(resolve(member('/')+Array(1025).fill('x').join(NL),mount()).reason,'membership-line-cap');
});
test('missing/permission fields stay UNKNOWN and never become zero',async()=>{
 const f=fixture(service,mount(),{['/sys/fs/cgroup'+service+'/cpu.stat']:unknown('EACCES')});const c=await collectCgroup(f);
 assert.deepEqual(c.hierarchy[0].fields['cpu.stat'],unknown('EACCES'));
 assert.deepEqual(c.hierarchy[0].fields['cpu.max'],unknown('ENOENT'));
 assert.ok(c.hierarchy.every(row=>Object.keys(row.fields).length===CGROUP_FIELDS.length));
});
test('nonmappable/v1 retains separately scoped root but never falls back to root as service',async()=>{
 const f=fixture('/outside',mount('/delegate'));const c=await collectCgroup(f);
 assert.equal(c.resolution.status,'unknown');assert.deepEqual(c.hierarchy,[]);assert.match(c.root.scope,/not-inferred-service/);
 assert.ok(f.reads.every(r=>r.path.startsWith('/proc/self/')||r.path.startsWith('/sys/fs/cgroup/')));
 assert.equal(f.reads.length,2+CGROUP_FIELDS.length);
});
test('bounded file reader distinguishes exact cap, over cap, missing file',async()=>{
 const dir=await mkdtemp(join(tmpdir(),'cgroup-reader-test-'));
 try{const p=join(dir,'data');await writeFile(p,'x'.repeat(FIELD_BYTES));assert.equal((await boundedText(p)).status,'known');
  await writeFile(p,'x'.repeat(FIELD_BYTES+1));assert.deepEqual(await boundedText(p),unknown('byte-cap'));
  assert.deepEqual(await boundedText(join(dir,'missing')),unknown('ENOENT'));
 }finally{await rm(dir,{recursive:true});}
});


// Opt-in host metadata uses fake public files and already-owned PID fixtures only.
import { createBrowserHostEvidence, hashHostFile } from './browser-host-evidence.mjs';
import { createHash } from 'node:crypto';
const browserItem = { pid: 100, ppid: 1, startTicks: '100', executable: '/chrome/chrome', type: 'browser' };
const gpuItem = { pid: 101, ppid: 100, startTicks: '200', executable: '/chrome/chrome', type: 'gpu-process' };
function hostFixture(overrides = {}) {
 const paths = [], hashes = [];
 const read = async (path, cap) => {
  paths.push(path);
  if (['/proc/100/cgroup', '/proc/101/cgroup'].includes(path)) return known(member(service));
  if (path.endsWith('/mountinfo')) return known(mount());
  if (path === '/sys/fs/cgroup/cpu.stat') return known('nr_throttled 0' + NL);
  if (path === '/sys/fs/cgroup' + service + '/cpu.stat') return known('nr_throttled 17' + NL + 'throttled_usec 4500' + NL);
  if (path === '/proc/cpuinfo') return known('vendor_id : TestVendor' + NL + 'model name : TestModel' + NL + 'flags : sse2' + NL + 'private : do-not-store' + NL);
  if (path.endsWith('/status')) return known('Cpus_allowed_list:\t0-3' + NL + 'private: do-not-store');
  if (path === '/proc/stat') return known('cpu 1 2 3 4 5 6 7 8' + NL + 'btime 999');
  return unknown('ENOENT');
 };
 const evidence = createBrowserHostEvidence({ environment: { LUMYTE_BROWSER_HOST_EVIDENCE: '1', GITHUB_RUN_ID: '123', SECRET_TOKEN: 'do-not-store' },
  read, list: async () => ['cpu0', 'cpu1', 'not-a-cpu'], verify: async () => true,
  hash: async path => { hashes.push(path); return { status: 'known', bytes: 1, sha256: 'a'.repeat(64) }; }, ...overrides });
 return { evidence, paths, hashes, read };
}

test('host option OFF performs zero additional reads, hashes, identity checks or listings', async () => {
 const fail = () => { throw Error('unexpected I/O'); };
 const c = createBrowserHostEvidence({ environment: {}, read: fail, list: fail, hash: fail, verify: fail });
 await c.start(browserItem); assert.equal(await c.sample([gpuItem]), undefined);
 assert.equal(c.finish().enabled, false);
});

test('owned GPU cgroup evidence distinguishes root0 from leaf17 and retains clocks and whitelisted fields', async () => {
 const f = hostFixture(); await f.evidence.start(browserItem);
 const sample = await f.evidence.sample([browserItem, gpuItem]); const metadata = f.evidence.finish();
 assert.equal(sample.processes[1].identity.type, 'gpu-process');
 assert.equal(sample.processes[1].identity.startTicks, '200');
 assert.equal(sample.processes[1].value.group.resolution.observedPid, 101);
 assert.equal(sample.processes[1].value.group.resolution.gpuProcessMembership, 'owned-gpu-process-membership-observed');
 const group = sample.groups[sample.processes[1].value.group.groupId];
 assert.equal(group.root.fields['cpu.stat'].value, 'nr_throttled 0' + NL);
 assert.match(group.hierarchy[0].fields['cpu.stat'].value, /nr_throttled 17/);
 assert.match(sample.monotonic_ns, /^[0-9]+$/); assert.match(sample.utc, /T/);
 assert.deepEqual(f.hashes, ['/chrome/chrome','/chrome/libvk_swiftshader.so','/chrome/vk_swiftshader_icd.json','/chrome/libvulkan.so.1']);
 assert.equal(metadata.host.cpu.fields.vendor_id, 'TestVendor');
 assert.equal(metadata.host.runner.GITHUB_RUN_ID, '123');
 assert.equal(JSON.stringify({sample, metadata}).includes('do-not-store'), false);
 assert.ok(f.paths.includes('/proc/101/cgroup')); assert.ok(!f.paths.includes('/proc/self/cgroup'));
});

test('identity reuse AFTER capture rejects owned PID evidence instead of relabeling new process', async () => {
 let calls = 0; const f = hostFixture({ verify: async () => ++calls === 1 });
 const sample = await f.evidence.sample([gpuItem]);
 assert.equal(sample.processes[0].status, 'unknown'); assert.equal(sample.groups.length, 0);
 f.evidence.finish();
});

test('identity not proven BEFORE capture never reads target PID metadata', async () => {
 const f = hostFixture({ verify: async () => false }); const s = await f.evidence.sample([gpuItem]);
 assert.equal(s.processes[0].status, 'unknown'); assert.ok(!f.paths.includes('/proc/101/cgroup')); f.evidence.finish();
});

test('missing, denied, oversized and hung diagnostic I/O yield UNKNOWN, not a rejected sample', async () => {
 for (const read of [async () => { throw Error('permission'); }, async () => unknown('byte-cap')]) {
  const f = hostFixture({read}); await f.evidence.start(browserItem); const s = await f.evidence.sample([gpuItem]);
  assert.equal(s.processes[0].value.group.resolution.status, 'unknown'); f.evidence.finish();
 }
 const f = hostFixture({ read: async () => new Promise(() => {}), startupBudgetMs: 1, sampleBudgetMs: 1 });
 await f.evidence.start(browserItem); assert.equal((await f.evidence.sample([gpuItem])).reason, 'pending-io');
 assert.equal(f.evidence.finish().host.facts.reason, 'diagnostic-budget');
});

test('serialized metadata and sample/process caps are explicit', async () => {
 const f = hostFixture({maxBytes: 65537}); await f.evidence.start(browserItem);
 const before = f.paths.length; const s = await f.evidence.sample([gpuItem]); const metadata = f.evidence.finish();
 assert.equal(metadata.truncated, true); assert.ok(metadata.dropped > 0); assert.ok(metadata.bytes <= 65537);
 assert.equal(s.status, 'unknown'); assert.ok(f.paths.length >= before);
 const g = hostFixture({maxProcesses: 1, maxSamples: 1});
 assert.equal((await g.evidence.sample([browserItem,gpuItem,{...gpuItem,pid:102}])).processes.length, 2);
 assert.equal((await g.evidence.sample([gpuItem])).reason, 'sample-cap'); g.evidence.finish();
});

test('hashing uses bounded chunks and SHA, cap/missing/abort are UNKNOWN not assertions', async () => {
 const dir = await mkdtemp(join(tmpdir(), 'browser-host-hash-'));
 try {
  const file = join(dir,'chrome'); const value = Buffer.alloc(65537, 42); await writeFile(file,value);
  const result = await hashHostFile(file); assert.equal(result.sha256,createHash('sha256').update(value).digest('hex'));
  assert.equal(result.bytes, value.length); assert.equal((await hashHostFile(file,{maxBytes:2})).status,'unknown');
  assert.equal((await hashHostFile(join(dir,'missing'))).status,'unknown');
  const c = new AbortController(); c.abort(); assert.equal((await hashHostFile(file,{signal:c.signal})).reason,'diagnostic-budget');
 } finally { await rm(dir,{recursive:true}); }
});

test('hung binary hash preserves basic CPU/kernel/Node facts, ignores late results, and starts no further hashes', async () => {
 let resolveHash, calls=0;const f=hostFixture({startupBudgetMs:5,hash:async()=>{calls++;return new Promise(resolve=>{resolveHash=resolve;});}});
 await f.evidence.start(browserItem);const metadata=f.evidence.finish();
 assert.equal(metadata.host.cpu.fields['model name'],'TestModel');
 assert.equal(metadata.host.node,process.version);
 assert.equal(metadata.host.browserFiles.reason,'diagnostic-budget');
 assert.equal(metadata.host.budgetMs,5);assert.match(metadata.host.startedMonotonic_ns,/^[0-9]+$/);
 const frozen=JSON.stringify(metadata), reads=f.paths.length;
 resolveHash({status:'known',bytes:1,sha256:'a'.repeat(64)});
 await new Promise(resolve=>setImmediate(resolve));
 assert.equal(JSON.stringify(metadata),frozen);assert.equal(f.paths.length,reads);assert.equal(calls,1);
});


test('normal CI enables evidence only on UI transitions and preserves original runner and always upload', async () => {
 const {readFile}=await import('node:fs/promises');
 const workflow=await readFile(new URL('../../.github/workflows/composition.yml',import.meta.url),'utf8');
 const lines=workflow.split(String.fromCharCode(10));
 const first=lines.findIndex(l=>l==='  browser-ui-transitions:');assert.ok(first>=0);
 let end=lines.findIndex((l,i)=>i>first&&l.startsWith('  ')&&l[2]!==' '&&l.trimEnd().endsWith(':'));
 if(end<0)end=lines.length;
 const job=lines.slice(first,end).join(String.fromCharCode(10));
 assert.equal(workflow.split('LUMYTE_BROWSER_HOST_EVIDENCE:').length-1,1);
 assert.ok(job.includes("LUMYTE_BROWSER_HOST_EVIDENCE: '1'"));
 const step=job.slice(job.indexOf('    - name: Browser / platform API integration'),job.indexOf('    - name: Upload results'));
 assert.ok(step.includes('dotnet run --project build -c Release --no-build --no-restore -- --target Test --lane integration --platform browser --configuration Release --browser-case ui-transitions --no-build --no-restore'));
 assert.ok(!/continue-on-error|node |--retry/.test(step));
 const upload=job.slice(job.indexOf('    - name: Upload results'));
 assert.ok(upload.includes('if: always()'));assert.ok(upload.includes('path: artifacts/test-results/'));
 const build=await readFile(new URL('../../build/Build.Browser.cs',import.meta.url),'utf8');
 assert.ok(build.includes('"tools/graphics/browser-process-recorder.test.mjs", "tools/graphics/browser-host-evidence.test.mjs"'));
});


test('optional hung frequency enumeration preserves collected owned GPU evidence', async () => {
 let release; const f=hostFixture({list:async()=>new Promise(resolve=>{release=resolve;})});
 const sample=await f.evidence.sample([gpuItem]);const metadata=f.evidence.finish();
 assert.equal(sample.processes[0].identity.type,'gpu-process');
 assert.equal(sample.frequency.reason,'optional-frequency-budget');
 const before=f.paths.length, frozen=JSON.stringify({sample,metadata});
 release(['cpu0']);await new Promise(resolve=>setImmediate(resolve));
 assert.equal(f.paths.length,before);assert.equal(JSON.stringify({sample,metadata}),frozen);
});

test('finish during startup prevents late host metadata writes', async () => {
 let entered,release;const waiting=new Promise(resolve=>{entered=resolve;});
 const f=hostFixture({startupBudgetMs:5,read:async()=>{entered();return new Promise(resolve=>{release=resolve;});}});
 const start=f.evidence.start(browserItem);await waiting;const metadata=f.evidence.finish(),frozen=JSON.stringify(metadata);
 release(known('late-data'));await start;
 assert.equal(JSON.stringify(metadata),frozen);assert.equal(metadata.host,undefined);
});


// Resource bound: a timed-out syscall may remain pending, but must not multiply.
test('pending raw read blocks later startup/sample I/O across budget expirations', async () => {
 const releases=[];let reads=0,hashes=0;
 const f=hostFixture({startupBudgetMs:2,sampleBudgetMs:2,
  read:async()=>{reads++;return new Promise(resolve=>releases.push(resolve));},
  hash:async()=>{hashes++;return unknown('fake');}});
 try{
  await f.evidence.start(browserItem);
  for(let i=0;i<3;i++)await f.evidence.sample([gpuItem]);
  assert.equal(reads,1);assert.equal(hashes,0);
 }finally{
  const metadata=f.evidence.finish(),frozen=JSON.stringify(metadata),before=reads;
  for(const release of releases)release(unknown('released'));
  await new Promise(resolve=>setImmediate(resolve));
  assert.equal(reads,before);assert.equal(JSON.stringify(metadata),frozen);
 }
});

test('pending nested frequency list blocks new collections after outer sample has completed', async () => {
 const releases=[];let lists=0;
 const f=hostFixture({list:async()=>{lists++;return new Promise(resolve=>releases.push(resolve));}});
 try{
  const first=await f.evidence.sample([gpuItem]);
  assert.equal(first.processes[0].identity.type,'gpu-process');
  assert.equal(first.frequency.reason,'optional-frequency-budget');
  const before=f.paths.length;
  for(let i=0;i<3;i++){
   const result=await f.evidence.sample([gpuItem]);
   assert.equal(result.reason,'pending-io');
  }
  assert.equal(lists,1);assert.equal(f.paths.length,before);
 }finally{
  const metadata=f.evidence.finish(),frozen=JSON.stringify(metadata),before=f.paths.length;
  for(const release of releases)release(['cpu0']);
  await new Promise(resolve=>setImmediate(resolve));
  assert.equal(f.paths.length,before);assert.equal(JSON.stringify(metadata),frozen);
 }
});

test('pending hash keeps CPU facts but prevents new reads or another hash until raw work settles', async () => {
 const releases=[];let hashes=0;
 const f=hostFixture({startupBudgetMs:5,hash:async()=>{hashes++;return new Promise(resolve=>releases.push(resolve));}});
 try{
  await f.evidence.start(browserItem);const before=f.paths.length;
  for(let i=0;i<3;i++){await f.evidence.start(browserItem);await f.evidence.sample([gpuItem]);}
  assert.equal(hashes,1);assert.equal(f.paths.length,before);
 }finally{
  const metadata=f.evidence.finish(),frozen=JSON.stringify(metadata),before=f.paths.length;
  assert.equal(metadata.host.cpu.fields['model name'],'TestModel');
  for(const release of releases)release(unknown('released'));
  await new Promise(resolve=>setImmediate(resolve));
  assert.equal(hashes,1);assert.equal(f.paths.length,before);assert.equal(JSON.stringify(metadata),frozen);
 }
});


test('pending identity verification blocks all new collection until its original promise settles', async () => {
 let release,calls=0;
 const f=hostFixture({sampleBudgetMs:5,verify:async()=>{
  calls++;return calls===1?new Promise(resolve=>{release=resolve;}):true;
 }});
 try{
  const first=await f.evidence.sample([gpuItem]);assert.equal(first.reason,'diagnostic-budget');
  const before=f.paths.length;
  for(let i=0;i<3;i++)assert.equal((await f.evidence.sample([gpuItem])).reason,'pending-io');
  assert.equal(calls,1);assert.equal(f.paths.length,before);
  release(true);await new Promise(resolve=>setImmediate(resolve));
  const recovered=await f.evidence.sample([gpuItem]);
  assert.equal(recovered.processes[0].identity.type,'gpu-process');assert.ok(calls>1);
 }finally{
  release?.(true);const metadata=f.evidence.finish(),frozen=JSON.stringify(metadata),before=f.paths.length;
  assert.equal((await f.evidence.sample([gpuItem])).reason,'collector-stopped');
  await new Promise(resolve=>setImmediate(resolve));
  assert.equal(f.paths.length,before);assert.equal(JSON.stringify(metadata),frozen);
 }
});


for (const phase of ['before', 'after']) test('renderer verify throw '+phase+' capture preserves prior owned GPU evidence', async () => {
 let rendererChecks=0;
 const renderer={...gpuItem,pid:102,type:'renderer'};
 const f=hostFixture({verify:async item=>{
  if(item.pid===102&&++rendererChecks%2===(phase==='before'?1:0))throw Error('private proc/link failure details');
  return true;
 }});
 try{
  for(let i=0;i<2;i++){
   const sample=await f.evidence.sample([browserItem,gpuItem,renderer]);
   assert.equal(sample.processes[1].identity.type,'gpu-process');
   assert.equal(sample.processes[1].value.group.resolution.observedPid,101);
   assert.equal(sample.processes[2].status,'unknown');
   assert.equal(JSON.stringify(sample).includes('private proc/link failure'),false);
   if(phase==='before')rendererChecks=0;
  }
 }finally{f.evidence.finish();}
});

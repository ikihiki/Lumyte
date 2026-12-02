import test from 'node:test';
import assert from 'node:assert/strict';
import { mkdtemp,writeFile,rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { resolveCgroupV2 as resolve,collectCgroup,boundedText,CGROUP_FIELDS,MAX_DEPTH,PROC_BYTES,FIELD_BYTES } from './cgroup.mjs';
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
test('both collectors use the same resolver and retain procstat/PSI/UTC/monotonic capture',async()=>{
 const {readFile}=await import('node:fs/promises');
 for(const name of ['host.mjs','pressure.mjs']){const code=await readFile(new URL(name,import.meta.url),'utf8');assert.ok(code.includes("import { collectCgroup } from './cgroup.mjs'"));assert.ok(code.includes('await collectCgroup()'));}
 const p=await readFile(new URL('pressure.mjs',import.meta.url),'utf8');for(const s of ['/proc/stat','/proc/pressure/cpu','monotonic_ns','utc:','slice(0,256)','clearInterval(timer)'])assert.ok(p.includes(s));
});

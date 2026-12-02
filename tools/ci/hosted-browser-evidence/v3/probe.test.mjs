import test from 'node:test';
import assert from 'node:assert/strict';
import { installWebGpuProbe } from './probe.mjs';
function fixture(options) {
 const calls=[]; let tick=0;
 class GPUQueue { submit(value) { calls.push(['submit',this,value]); return value; } onSubmittedWorkDone() { calls.push(['fence',this]); return this.promise; } }
 class GPUDevice { constructor(){ this.queue=new GPUQueue(); } createShaderModule(value){ calls.push(['shader',this,value]); if(this.error)throw this.error; return this.module={}; } createRenderPipeline(value){ calls.push(['pipeline',this,value]); return this.pipeline={}; } createRenderPipelineAsync(value){ calls.push(['async',this,value]); return this.promise; } }
 class GPUAdapter { requestDevice(value){calls.push(['device',this,value]);return this.promise;} }
 class GPUCommandEncoder { finish(value){calls.push(['finish',this,value]);return this.buffer={};} }
 const target={GPUQueue,GPUDevice,GPUAdapter,GPUCommandEncoder,performance:{now:()=>++tick}};
 installWebGpuProbe(target,options);
 return {target,calls,device:new GPUDevice(),adapter:new GPUAdapter(),snapshot:()=>target.__lumyteWebGpuProbeSnapshot()};
}
test('receiver, argument identity, exact code, shader and pipeline identity, descriptor projection',()=>{
 const f=fixture(), d=f.device, desc={code:'@fragment fn main() {} // 日本語'};
 const module=d.createShaderModule(desc);assert.equal(module,d.module);assert.deepEqual(f.calls[0],['shader',d,desc]);
 d.createShaderModule(desc); const p={vertex:{module,entryPoint:'v',constants:{k:2}},fragment:{module,entryPoint:'f',targets:[{format:'rgba8unorm'}]},multisample:{count:4}};
 assert.equal(d.createRenderPipeline(p),d.pipeline); const s=f.snapshot();assert.equal(s.codes.length,1);assert.equal(s.codes[0].code,desc.code);
 const row=s.rows.find(r=>r.method==='createRenderPipeline');assert.equal(row.vertex.entryPoint,'v');assert.equal(row.vertex.constants.k,2);assert.equal(row.sampleCount,4);assert.equal(row.targets[0].format,'rgba8unorm');
});
test('original synchronous exception identity unchanged',()=>{const f=fixture();f.device.error=new Error('same');assert.throws(()=>f.device.createShaderModule({code:'x'}),e=>e===f.device.error);assert.equal(f.snapshot().rows[0].status,'throw');});
test('original promises and rejection objects unchanged; no extra GPU calls',async()=>{
 const f=fixture(),q=f.device.queue, error=new Error('rejection');q.promise=Promise.reject(error);assert.equal(q.onSubmittedWorkDone(),q.promise);await assert.rejects(q.promise,e=>e===error);
 f.device.promise=Promise.resolve({pipeline:true});assert.equal(f.device.createRenderPipelineAsync({}),f.device.promise);await f.device.promise;
 f.adapter.info={architecture:'swiftshader'};f.adapter.promise=Promise.resolve(f.device);const desc={};assert.equal(f.adapter.requestDevice(desc),f.adapter.promise);await f.adapter.promise;await Promise.resolve();
 assert.deepEqual(f.calls.map(c=>c[0]),['fence','async','device']);assert.equal(f.snapshot().rows.find(r=>r.method==='requestDevice'&&r.status==='fulfilled').queueId,f.snapshot().rows[0].receiverId);
});
test('caller iterable is not consumed, arrays identify finished buffers, no extra fences',()=>{
 const f=fixture();let reads=0;const iterator={*[Symbol.iterator](){reads++;yield {};}};assert.equal(f.device.queue.submit(iterator),iterator);assert.equal(reads,0);
 const encoder=new f.target.GPUCommandEncoder(), buffer=encoder.finish({label:'x'});const array=[buffer];assert.equal(f.device.queue.submit(array),array);
 const rows=f.snapshot().rows;assert.equal(rows.find(r=>r.method==='finish').commandBufferId,rows.filter(r=>r.method==='submit')[1].commandBufferIds[0]);assert.deepEqual(f.calls.map(c=>c[0]),['submit','finish','submit']);
});
test('bounds mark dropped records and code without changing returns',()=>{
 const f=fixture({maxBytes:900,maxRecords:2});for(let i=0;i<10;i++)f.device.createShaderModule({code:'x'.repeat(1000)+i});const s=f.snapshot();assert.equal(s.truncated,true);assert.ok(s.dropped>0);assert.ok(s.droppedCodes>0);assert.ok(s.bytes<=900);assert.ok(s.rows.length<=2);assert.equal(f.calls.length,10);
});

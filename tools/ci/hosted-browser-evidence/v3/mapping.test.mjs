import test from 'node:test';
import assert from 'node:assert/strict';
import { installWebGpuProbe } from './probe.mjs';
function fixture(options) {
 const calls=[];let ticks=0;
 function call(method,self,args,result){calls.push({method,self,args});if(self.error)throw self.error;return result;}
 class GPURenderPassEncoder {
 setPipeline(...a){return call('setPipeline',this,a,7);} setViewport(...a){return call('setViewport',this,a,8);} setScissorRect(...a){return call('setScissorRect',this,a,9);}
 draw(...a){return call('draw',this,a,10);}drawIndexed(...a){return call('drawIndexed',this,a,11);}drawIndirect(...a){return call('drawIndirect',this,a,12);}drawIndexedIndirect(...a){return call('drawIndexedIndirect',this,a,13);}end(...a){return call('end',this,a,14);}
 }
 class GPUCommandEncoder {beginRenderPass(...a){return call('beginRenderPass',this,a,new GPURenderPassEncoder());}finish(...a){return call('finish',this,a,{});}}
 class GPUDevice {createCommandEncoder(...a){return call('createCommandEncoder',this,a,new GPUCommandEncoder());}}
 class GPUQueue {submit(...a){return call('submit',this,a,15);}onSubmittedWorkDone(...a){return call('onSubmittedWorkDone',this,a,this.promise);}}
 const target={GPUDevice,GPUCommandEncoder,GPURenderPassEncoder,GPUQueue,performance:{now:()=>++ticks}};installWebGpuProbe(target,options);
 return {target,calls,device:new GPUDevice(),queue:new GPUQueue(),snapshot:()=>target.__lumyteWebGpuProbeSnapshot()};
}
test('two passes, multiple pipelines, draw args, state and finish/submit ownership',async()=>{
 const f=fixture(),descriptor={label:'encoder'},e=f.device.createCommandEncoder(descriptor),view={format:'rgba8unorm'},a={},b={};
 const pd={colorAttachments:[{view,loadOp:'clear',storeOp:'store',clearValue:{r:0,g:0,b:0,a:1}}]};
 const p=e.beginRenderPass(pd);assert.equal(p.setPipeline(a),7);p.setViewport(0,0,240,180,0,1);p.setScissorRect(1,2,230,170);assert.equal(p.draw(6,2,3,4),10);p.setPipeline(b);p.drawIndexed(9,3,1,-2,7);assert.equal(p.end(),14);
 const q=e.beginRenderPass({colorAttachments:[{view}]});q.setPipeline(a);const indirect={};assert.equal(q.drawIndirect(indirect,16),12);q.drawIndexedIndirect(indirect,32);q.end();
 const buffer=e.finish({label:'commands'});assert.equal(f.queue.submit([buffer]),15);f.queue.promise=Promise.resolve();assert.equal(f.queue.onSubmittedWorkDone(),f.queue.promise);await f.queue.promise;
 const s=f.snapshot(),rows=s.rows,create=rows.find(r=>r.method==='createCommandEncoder'),passes=rows.filter(r=>r.method==='beginRenderPass'),pipelineRows=rows.filter(r=>r.method==='setPipeline'),draws=rows.filter(r=>r.method.startsWith('draw')),finish=rows.find(r=>r.method==='finish'),submit=rows.find(r=>r.method==='submit');
 assert.equal(passes.length,2);assert.equal(passes[0].encoderId,create.encoderId);assert.equal(passes[1].encoderId,create.encoderId);assert.notEqual(passes[0].passId,passes[1].passId);assert.equal(passes[0].colorAttachments[0].format,'rgba8unorm');
 assert.equal(draws[0].pipelineId,pipelineRows[0].pipelineId);assert.equal(draws[1].pipelineId,pipelineRows[1].pipelineId);assert.equal(draws[2].pipelineId,pipelineRows[0].pipelineId);assert.deepEqual(draws[0].drawArgs,[6,2,3,4]);assert.deepEqual(draws[1].drawArgs,[9,3,1,-2,7]);assert.deepEqual(draws[0].viewport,[0,0,240,180,0,1]);assert.deepEqual(draws[0].scissor,[1,2,230,170]);assert.equal(draws[2].drawOrdinal,1);assert.equal(draws[2].indirectOffset,16);assert.equal(draws[3].indirectOffset,32);
 assert.deepEqual(finish.passIds,passes.map(r=>r.passId));assert.equal(submit.commandMappings[0].encoderId,create.encoderId);assert.equal(submit.commandMappings[0].commandBufferId,finish.commandBufferId);assert.equal(f.calls[0].self,f.device);assert.equal(f.calls[0].args[0],descriptor);assert.equal(f.calls[1].args[0],pd);
 assert.deepEqual(f.calls.map(c=>c.method),['createCommandEncoder','beginRenderPass','setPipeline','setViewport','setScissorRect','draw','setPipeline','drawIndexed','end','beginRenderPass','setPipeline','drawIndirect','drawIndexedIndirect','end','finish','submit','onSubmittedWorkDone']);
 assert.equal(s.truncated,false);
});
test('do not invoke attachment getters or consume descriptor iterables',()=>{
 const f=fixture();let gets=0,iterations=0;const view={get format(){gets++;return 'bad';}},attachment={view,get loadOp(){gets++;return 'bad';}};
 const e=f.device.createCommandEncoder(),p=e.beginRenderPass({colorAttachments:[attachment]});p.end();e.beginRenderPass({colorAttachments:{*[Symbol.iterator](){iterations++;yield attachment;}}}).end();const b=e.finish();f.queue.submit({*[Symbol.iterator](){iterations++;yield b;}});assert.equal(gets,0);assert.equal(iterations,0);
});
test('same errors preserved, failed pipeline call does not update mapping',()=>{
 const f=fixture(),e=f.device.createCommandEncoder(),p=e.beginRenderPass({}),a={};p.setPipeline(a);const err=new Error('same');p.error=err;assert.throws(()=>p.setPipeline({}),x=>x===err);delete p.error;p.draw(3);const rows=f.snapshot().rows;assert.equal(rows.find(r=>r.method==='draw').pipelineId,rows.find(r=>r.method==='setPipeline').pipelineId);assert.equal(f.calls.filter(c=>c.method==='setPipeline').length,2);
});
test('pass mapping bound discloses loss without skipping forwarded work',()=>{
 const f=fixture(),e=f.device.createCommandEncoder();for(let i=0;i<260;i++)e.beginRenderPass({}).end();e.finish();const s=f.snapshot();assert.equal(s.droppedMappings,4);assert.equal(s.truncated,true);const r=s.rows.find(r=>r.method==='finish');assert.equal(r.passIds.length,256);assert.equal(r.passCount,260);assert.equal(r.mappingTruncated,true);assert.equal(f.calls.filter(c=>c.method==='beginRenderPass').length,260);
});

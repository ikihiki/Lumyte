import { readFile, writeFile } from 'node:fs/promises';
import { pathToFileURL } from 'node:url';
import { createHash } from 'node:crypto';
const accepted = new Set(['5fd49690a3c19e9bc73d15baceb377f196a62efb7b108f4c28be57c425cee2b4','92e22049cdbf1c6171bf64c773e37b534bff4d0de6e848730b502c1bfdd92eb9','7457e2a8980340acfa7f7188565db08e52f4d2366e9f71cbc021b76f9153d162']);
export function decode(snapshot) {
 const buffers=new Map(),groups=new Map(),passes=new Map(),ops=new Map(),commands=new Map(),modules=new Map(),pipelines=new Map(),out=[];
 let revision=0;
 const check=(n)=>{if(!Number.isSafeInteger(n)||n<0)throw Error('invalid offset/count');return n;};
 function read(id,offset,length){check(offset);check(length);const b=buffers.get(id);if(!b||offset+length>b.size)throw Error('buffer/range missing');const result=Buffer.alloc(length);for(let i=0;i<length;i++){let found=false;for(let j=b.segments.length-1;j>=0;j--){const s=b.segments[j];if(offset+i>=s.offset&&offset+i<s.offset+s.length){if(!s.bytes)throw Error('unknown upload/copy bytes');result[i]=s.bytes[offset+i-s.offset];found=true;break;}}if(!found)throw Error('uncovered buffer byte');}return result;}
 function write(id,offset,length,bytes,provenance){const b=buffers.get(id);if(!b)return;check(offset);check(length);if(offset+length>b.size)throw Error('out of buffer write');b.segments=b.segments.filter(s=>!(s.offset>=offset&&s.offset+s.length<=offset+length));b.segments.push({offset,length,bytes,provenance,revision:++revision});}
 function op(r){const list=ops.get(r.encoderId)??[];list.push(r);ops.set(r.encoderId,list);}
 function decodeDraw(r,group){
  const pipeline=pipelines.get(r.pipelineId);if(!pipeline||!accepted.has(pipeline.sha))return null;
  const result={callId:r.callId,passId:r.passId,pipelineId:r.pipelineId,fragmentSha:pipeline.sha,drawArgs:r.drawArgs,shadowRevision:revision,status:'UNKNOWN'};
  try{
   if(snapshot.truncated)throw Error('capture truncated: cannot prove full history');
   if(!group||group.dynamicOffsets.length)throw Error('missing/unsupported bind group offsets');
   const entries=groups.get(group.id);if(!Array.isArray(entries))throw Error('missing binding entries');
   const entry=n=>{const e=entries.find(e=>e.binding===n);if(!e?.bufferId)throw Error('missing buffer binding '+n);return e;};
   const inputReads=new Map();
   const bindRead=(binding,offset,length)=>{const e=entry(binding),b=buffers.get(e.bufferId);const limit=e.size??(b?.size-e.offset);if(check(offset)+check(length)>limit)throw Error('binding range exceeded');const absolute=e.offset+offset,bytes=read(e.bufferId,absolute,length);inputReads.set(binding+':'+offset+':'+length,{binding,bufferId:e.bufferId,offset:absolute,length,sha256:createHash('sha256').update(bytes).digest('hex'),versions:b.segments.filter(s=>s.offset<absolute+length&&s.offset+s.length>absolute).map(s=>({revision:s.revision,offset:s.offset,length:s.length,provenance:s.provenance}))});return bytes;};
   const uniform=bindRead(8,0,64),ref=(b,o)=>({id:b.readUInt32LE(o),offset:b.readUInt32LE(o+4),count:b.readUInt32LE(o+8)});
   const pools=new Map();for(const line of pipeline.code.split(String.fromCharCode(10))){const m=line.match(/@binding[(]([0-9]+)[)].*var<storage, read> lumyteBuffer([0-9]+)_0/);if(m)pools.set(+m[2],+m[1]);}
   function load(reference,index,stride){if(!reference.count)throw Error('zero reference count');const pool=bindRead(9,reference.id*16+8,4).readUInt32LE(0);const binding=pools.get(pool);if(binding===undefined)throw Error('missing physical pool');return bindRead(binding,reference.offset+Math.min(index,reference.count-1)*stride,stride);}
   const recordRef=ref(uniform,0),metadataRef=ref(uniform,16),first=uniform.readUInt32LE(32),count=uniform.readUInt32LE(36);if(!count)throw Error('zero recordCount');
   const page=load(metadataRef,0,64),directory=ref(page,0),numeric=ref(page,32),images=ref(page,48);
   const directoryAt=id=>{const b=load(directory,id,16);return{kind:b.readUInt32LE(0),payloadOffset16:b.readUInt32LE(4),payloadLength16:b.readUInt32LE(8)};};
   function closure(root){const seen=new Set(),pending=[root],nodes=[];while(pending.length){const id=pending.pop();if(!id||seen.has(id))continue;if(id>=directory.count)throw Error('invalid child directory id');seen.add(id);if(seen.size>255)throw Error('closure exceeds expected bound');const e=directoryAt(id),node={id,...e,children:[]};if([6,7,8].includes(e.kind)){const cell=load(numeric,e.payloadOffset16,16);node.children.push(cell.readUInt32LE(0));if(e.kind===7)node.children.push(cell.readUInt32LE(4));}else if(e.kind===9){if(e.payloadOffset16%8)throw Error('unaligned image payload');node.children.push(load(images,e.payloadOffset16/8,128).readUInt32LE(64));}else if(e.kind>9)throw Error('unknown paint kind');if(node.children.some(child=>child>=id))throw Error('non-topological/cyclic graph');pending.push(...node.children);nodes.push(node);}return{countIncludingSentinel:seen.size+1,nodes:nodes.sort((a,b)=>a.id-b.id)};}
   if(r.method!=='draw'||!Array.isArray(r.drawArgs))throw Error('unsupported indexed/indirect draw');const instanceCount=r.drawArgs[1]??1,firstInstance=r.drawArgs[3]??0;if(instanceCount>256)throw Error('instance cap');
   result.records=[];for(let i=0;i<instanceCount;i++){const index=Math.min(first+Math.min(firstInstance+i,count-1),recordRef.count-1),record=load(recordRef,index,96),paintId=record.readUInt32LE(8),root=directoryAt(paintId),c=closure(paintId);if(c.countIncludingSentinel>8)throw Error('closure incompatible with actual capacity8 shader');result.records.push({recordIndex:index,recordKind:record.readUInt32LE(0),paintId,rootKind:root.kind,branch:root.kind===0?'transparent':root.kind<=5?'leaf':'graph',...c});}result.inputReads=[...inputReads.values()];result.status='KNOWN';
  }catch(e){delete result.records;result.reason=String(e.message);}return result;
 }
 for(const r of snapshot.rows){if(r.status!=='returned')continue;
  if(r.method==='createShaderModule'){const c=snapshot.codes.find(c=>c.id===r.codeId);if(c)modules.set(r.moduleId,{code:c.code,sha:createHash('sha256').update(c.code).digest('hex')});}
  if(r.method==='createRenderPipeline')pipelines.set(r.resultId,modules.get(r.fragment?.moduleId));
  if(r.method==='createBuffer'&&Number.isSafeInteger(r.size))buffers.set(r.bufferId,{size:r.size,segments:[]});
  if(r.method==='unmap'&&!r.excludedReadback){const b=buffers.get(r.bufferId);if(b){if(!Array.isArray(r.ranges))b.segments=[];else for(const range of r.ranges){if(range.unknown){b.segments=[];continue;}const bytes=Buffer.from(range.base64??'','base64');if(bytes.length!==range.length)throw Error('malformed capture range');write(r.bufferId,range.offset,range.length,bytes,{uploadVersion:r.uploadVersion});}}}
  if(r.method==='destroy')buffers.delete(r.bufferId);
  if(r.method==='createBindGroup')groups.set(r.bindGroupId,r.entries);
  if(r.method==='beginRenderPass'){passes.set(r.passId,{encoderId:r.encoderId,group:null});}
  if(r.method==='setBindGroup'&&r.bindGroupIndex===0){const p=passes.get(r.passId);if(p)p.group=Array.isArray(r.dynamicOffsets)?{id:r.bindGroupId,dynamicOffsets:r.dynamicOffsets}:null;}
  if(r.method==='copyBufferToBuffer'||r.unsupportedWrite||r.unsupportedCompute)op(r);
  if(['draw','drawIndexed','drawIndirect','drawIndexedIndirect'].includes(r.method)){const p=passes.get(r.passId);if(p)op({...r,encoderId:p.encoderId,group:p.group});}
  if(r.method==='finish')commands.set(r.commandBufferId,ops.get(r.encoderId)??[]);
  if(r.method==='submit'){
   if(!Array.isArray(r.commandBufferIds)){out.push({status:'UNKNOWN',reason:'uninspected submission iterable'});continue;}
   for(const id of r.commandBufferIds){const list=commands.get(id);if(!list){out.push({status:'UNKNOWN',reason:'missing command mapping'});continue;}for(const command of list){if(command.unsupportedCompute){for(const b of buffers.values())b.segments=[];continue;}if(command.unsupportedWrite){const b=buffers.get(command.destinationId);if(b)b.segments=[];continue;}if(command.method==='copyBufferToBuffer'){let bytes;try{if(command.size>1024*1024)throw Error('copy cap');bytes=read(command.sourceId,command.sourceOffset,command.size);}catch{}write(command.destinationId,command.destinationOffset,command.size,bytes,{sourceId:command.sourceId,sourceOffset:command.sourceOffset});}else{const result=decodeDraw(command,command.group);if(result)out.push({...result,submitCallId:r.callId,commandBufferId:id});}}}
  }
 }
 return{version:1,diagnosticOnly:true,abi:'exact accepted image-small WGSL SHA, LE root64/ref16/record96/page64/directory16/image128',captureTruncated:snapshot.truncated,draws:out};
}
if(process.argv[1]&&import.meta.url===pathToFileURL(process.argv[1]).href){const file=process.argv[2];if(!file)throw Error('Usage: node decode.mjs capture.json [output.json]');const raw=await readFile(file,'utf8'),result=decode(JSON.parse(raw).snapshot);result.inputSha256=createHash('sha256').update(raw).digest('hex');await writeFile(process.argv[3]??file+'.decoded.json',JSON.stringify(result,null,2));console.log(JSON.stringify({draws:result.draws.length,known:result.draws.filter(d=>d.status==='KNOWN').length,unknown:result.draws.filter(d=>d.status==='UNKNOWN').length}));}

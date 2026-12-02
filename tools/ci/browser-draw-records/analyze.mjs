import { readFile, writeFile } from "node:fs/promises";
import { pathToFileURL } from "node:url";
import { projectBrowserDrawTrace } from "../../graphics/browser-draw-trace.mjs";
const methods=["draw","drawIndexed","drawIndirect","drawIndexedIndirect","dispatchWorkgroups","dispatchWorkgroupsIndirect","executeBundles"];
export function analyze(manifest) {
 const groups=new Map(), hashes=new Map(), brackets=new Map(); let rejected=0;
 for(const row of manifest.records??[]) {
  const ctx=String(row.executionContextId??"UNKNOWN");const d=row.diagnostic;
  if(d?.source==="gpu"&&d.method==="submit") {
   if(d.status==="start")brackets.set(ctx,d.id??null);
   else if(["returned","throw"].includes(d.status))brackets.delete(ctx);
  }
  if(d?.source!=="draw")continue;
  const {source,...wire}=d;const valid=projectBrowserDrawTrace("Browser Draw trace: "+JSON.stringify(wire));
  if(!valid){rejected++;continue;}
  if(valid.kind==="hash"){hashes.set(ctx+":"+valid.moduleId,valid);continue;}
  const key=ctx+":"+valid.submitId;
  if(!groups.has(key))groups.set(key,{context:ctx,submitId:valid.submitId,expectedParts:valid.parts,parts:new Set(),buffers:new Map(),pngIndices:new Set(),gpuSubmitId:brackets.get(ctx)??null,inconsistent:false});
  const g=groups.get(key);if(g.parts.has(valid.part)||g.expectedParts!==valid.parts)g.inconsistent=true;
  g.parts.add(valid.part);if(Number.isSafeInteger(row.pngIndex))g.pngIndices.add(row.pngIndex);
  for(const c of valid.commandBuffers){
   const cb=String(c.commandBufferId??("UNKNOWN-part-"+valid.part));
   if(!g.buffers.has(cb))g.buffers.set(cb,{commandBufferId:c.commandBufferId,operations:c.operations,methodCounts:c.methodCounts,omitted:c.omitted,unknown:c.unknown,rows:new Map()});
   const b=g.buffers.get(cb);
   if(JSON.stringify(b.methodCounts)!==JSON.stringify(c.methodCounts)||b.operations!==c.operations||b.omitted!==c.omitted)g.inconsistent=true;
   b.unknown ||= c.unknown;
   for(const r of c.rows){if(b.rows.has(r.order))g.inconsistent=true;b.rows.set(r.order,r);}
  }
 }
 const submissions=[];
 for(const g of groups.values()){
  const totals=Array(7).fill(0);let unknown=g.inconsistent||g.parts.size!==g.expectedParts;
  const buffers=[];
  for(const b of g.buffers.values()){
   const rows=[...b.rows.values()].sort((a,b)=>a.order-b.order);
   if(b.methodCounts===null||b.operations===null){unknown=true;}
   else {
    if(b.methodCounts.reduce((a,b)=>a+b,0)!==b.operations||rows.length+b.omitted!==b.operations)unknown=true;
    b.methodCounts.forEach((n,i)=>totals[i]+=n);
   }
   unknown ||= b.unknown;
   const outputRows=rows.map(r=>{
    const p=r.pipeline;
    const resolve=m=>{if(!m)return null;const h=hashes.get(g.context+":"+m.moduleId);return h?.hashStatus==="sha256"?{moduleId:m.moduleId,hash:h.hash,hashStatus:h.hashStatus}:m;};
    return {...r,pipeline:p?{pipelineId:p.pipelineId,vertex:resolve(p.vertex),fragment:resolve(p.fragment),compute:resolve(p.compute)}:null};
   });
   buffers.push({commandBufferId:b.commandBufferId,operations:b.operations,methodCounts:b.methodCounts,omitted:b.omitted,unknown:b.unknown,rows:outputRows});
  }
  submissions.push({context:g.context,submitId:g.submitId,gpuSubmitIdBySynchronousBracket:g.gpuSubmitId,pngIndices:[...g.pngIndices],frame:"UNKNOWN",partsSeen:g.parts.size,expectedParts:g.expectedParts,inconsistent:g.inconsistent,countsAreLowerBounds:unknown,methodCounts:Object.fromEntries(methods.map((m,i)=>[m,totals[i]])),commandBuffers:buffers});
 }
 return {version:1,rejectedRecords:rejected,submissions,limitations:["PNG context is not frame identity","Counters repeated in chunks are counted once per command buffer per submission","Incomplete parts and missing/indirect/bundle hooks imply lower bounds","Hash identifies a module, not a named source variant or shader CPU cost","DeviceBounds and paint closure are not read"]};
}
if(process.argv[1]&&import.meta.url===pathToFileURL(process.argv[1]).href){
 const value=JSON.parse(await readFile(process.argv[2],"utf8"));const summary=analyze(value);
 if(process.argv[3])await writeFile(process.argv[3],JSON.stringify(summary,null,2)+"\n",{flag:"wx"});
 else console.log(JSON.stringify(summary));
}

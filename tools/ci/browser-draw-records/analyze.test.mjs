import test from "node:test";
import assert from "node:assert/strict";
import { analyze } from "./analyze.mjs";
const row=order=>({order,passId:4,method:"draw",counts:[6,1,0,0],unknown:false,pipeline:null});
function event(part,parts,rows){return {pngIndex:19,executionContextId:2,diagnostic:{source:"draw",kind:"submit",submitId:1,atMs:3,frame:"UNKNOWN",part,parts,unknown:false,commandBuffers:[{commandBufferId:5,operations:2,methodCounts:[2,0,0,0,0,0,0],omitted:0,rows,unknown:false}]}};}
test("chunk counters counted once, orders combined, no invented frame ID",()=>{
 const r=analyze({records:[event(0,2,[row(1)]),event(1,2,[row(2)])]}).submissions[0];assert.equal(r.methodCounts.draw,2);assert.equal(r.commandBuffers[0].rows.length,2);assert.equal(r.frame,"UNKNOWN");assert.equal(r.countsAreLowerBounds,false);
});
test("missing chunks make counts a lower bound",()=>assert.equal(analyze({records:[event(0,2,[row(1)])]}).submissions[0].countsAreLowerBounds,true));
test("unknown private nested data rejected without copying it",()=>{const e=event(0,1,[row(1)]);e.diagnostic.commandBuffers[0].rawShader="SECRET";const r=analyze({records:[e]});assert.equal(r.rejectedRecords,1);assert.ok(!JSON.stringify(r).includes("SECRET"));});
test("draw events associate only to an explicit synchronous submit bracket",()=>{
 const records=[{executionContextId:2,diagnostic:{source:"gpu",method:"submit",status:"start",id:88}},event(0,1,[row(1),row(2)]),{executionContextId:2,diagnostic:{source:"gpu",method:"submit",status:"returned",id:88}}];assert.equal(analyze({records}).submissions[0].gpuSubmitIdBySynchronousBracket,88);
});

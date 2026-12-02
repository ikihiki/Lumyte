import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { pathToFileURL } from "node:url";
import { decode } from "./capture.mjs";
export function loadCase(directory){
 const names=readdirSync(directory).filter(n=>/^\d{3}\.json$/.test(n)).sort();if(!names.length||names.length>100)throw Error("capture-count");
 return names.map((name,i)=>{if(name!==String(i+1).padStart(3,"0")+".json")throw Error("capture-gap");const meta=JSON.parse(readFileSync(join(directory,name)));const image=decode(readFileSync(join(directory,name.replace(".json",".png"))));if(meta.index!==i+1||meta.width!==image.width||meta.height!==image.height||meta.rgbaSha256!==image.rgbaSha256||!Number.isFinite(meta.elapsedMs)||meta.elapsedMs<0)throw Error("capture-evidence");return {...meta,rgba:image.rgba};});
}
export function compare(a,b){
 if(a.length!==b.length)return {qualified:false,reason:"capture-count-mismatch",baselineCount:a.length,candidateCount:b.length};
 const differences=[];for(let i=0;i<a.length;i++){if(a[i].width!==b[i].width||a[i].height!==b[i].height||!a[i].rgba.equals(b[i].rgba))differences.push(i+1);}
 return {qualified:differences.length===0,exactPixels:differences.length===0,comparedCaptures:a.length,differentIndices:differences};
}
if(process.argv[1] && import.meta.url===pathToFileURL(process.argv[1]).href){
 const root=process.argv[2];const cases=JSON.parse(readFileSync(join(root,"cases.json")));const loaded=new Map();const comparisons=[];
 for(const c of cases){try{loaded.set(c.id,loadCase(join(root,c.id,"captures")));}catch{loaded.set(c.id,null);}}
 for(const [a,b] of [["normal-A","normal-B"],["seq-A1","seq-B1"],["seq-A2","seq-B2"],["same-A","same-B"]]){
 const x=loaded.get(a),y=loaded.get(b);comparisons.push({baseline:a,candidate:b,...(x&&y?compare(x,y):{qualified:false,reason:"incomplete-capture-evidence"})});
 }
 const seq=["seq-A1","seq-B1","seq-B2","seq-A2"].map(id=>({id,png19Ms:loaded.get(id)?.[18]?.elapsedMs??null}));
 const report={qualified:cases.length===8&&cases.every(x=>x.actualPass)&&comparisons.every(x=>x.qualified)&&seq.every(x=>Number.isFinite(x.png19Ms)&&x.png19Ms>0),cases,comparisons,sequencePng19:seq,performanceBoundary:"CapturePngAsync CPU wall latency, not GPU timestamps",limitations:["Two independent process observations per sequential variant are exploratory, not a distribution or a timeout-cause proof","Captures are compared ordinally only when counts match; no retry or favorable re-alignment","No performance adoption without complete exact-pixel agreement and broader gates"]};
 console.log(JSON.stringify(report,null,2));
}

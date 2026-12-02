import test from "node:test";
import assert from "node:assert/strict";
import { deflateSync } from "node:zlib";
import { mkdtempSync, readFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { capture, decode } from "./capture.mjs";
function png(color){
 const chunk=(tag,data)=>{const n=Buffer.alloc(4);n.writeUInt32BE(data.length);return Buffer.concat([n,Buffer.from(tag),data,Buffer.alloc(4)]);};
 const header=Buffer.alloc(13);header.writeUInt32BE(1);header.writeUInt32BE(1,4);header[8]=8;header[9]=6;
 return Buffer.concat([Buffer.from([137,80,78,71,13,10,26,10]),chunk("IHDR",header),chunk("IDAT",deflateSync(Buffer.from([0,...color]))),chunk("IEND",Buffer.alloc(0))]);
}
test("captures decoded full pixels and timing outside application operation",()=>{const p=png([1,2,3,4]);const d=mkdtempSync(join(tmpdir(),"lumyte-capture-"));capture(p,1,3.5,d);const j=JSON.parse(readFileSync(join(d,"001.json")));assert.equal(j.elapsedMs,3.5);assert.deepEqual([...decode(readFileSync(join(d,"001.png"))).rgba],[1,2,3,4]);assert.throws(()=>capture(p,1,3.5,d));});
test("capture is disabled without explicit directory",()=>assert.doesNotThrow(()=>capture(Buffer.from("not a png"),0,0,"")));
test("malformed images and nonfinite timings rejected",()=>{assert.throws(()=>decode(Buffer.alloc(8)));assert.throws(()=>capture(png([0,0,0,0]),1,Infinity,"/unused"));});
test("full-pixel identity detects differences not limited to original sampled coordinates",()=>assert.notEqual(decode(png([1,2,3,4])).rgbaSha256,decode(png([1,2,4,4])).rgbaSha256));

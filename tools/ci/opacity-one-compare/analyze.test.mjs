import test from "node:test";
import assert from "node:assert/strict";
import { compare } from "./analyze.mjs";
const pixel=(n)=>({width:1,height:1,rgba:Buffer.from([n,2,3,4])});
test("exact decoded equality qualifies without relaxing sampled-pixel tolerance",()=>assert.equal(compare([pixel(1)],[pixel(1)]).qualified,true));
test("one-channel difference fails even if original sampled tolerance could allow it",()=>{const r=compare([pixel(1)],[pixel(2)]);assert.equal(r.qualified,false);assert.deepEqual(r.differentIndices,[1]);});
test("capture counts are not silently aligned or retried",()=>assert.equal(compare([pixel(1)],[pixel(1),pixel(1)]).reason,"capture-count-mismatch"));
test("dimensions must match independently of raw byte equality",()=>{const b=pixel(1);b.width=2;assert.equal(compare([pixel(1)],[b]).qualified,false);});

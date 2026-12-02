import test from "node:test";
import assert from "node:assert/strict";
import { fixture, flush } from "./fixtures.mjs";

test("root capture receives a fixed isolated launcher and bounded identity proof, not only numeric PID",async()=>{
 const f=fixture();f.diagnostic.nativeCaptureStart({pngIndex:19});await flush();
 try{
  assert.equal(f.calls.length,1);
  assert.ok(f.calls[0].args.some(arg=>arg.endsWith("/collector/root_launcher.py")));
  assert.ok(f.calls[0].args.includes("/usr/bin/python3"));assert.ok(f.calls[0].args.includes("-I"));assert.ok(f.calls[0].args.includes("-S"));
  assert.ok(!f.calls[0].args.includes("record"));
 }finally{f.setTime(2000000000n);f.diagnostic.nativeCaptureEnd({pngIndex:19});f.calls[0]?.child.emit("close",78,null);await f.diagnostic.finish();}
});
test("a private nested identity cannot reach canonical or returned diagnostic summaries",async()=>{
 const f=fixture({verify:async proof=>{proof.startTicks="PRIVATE_SECRET_IDENTITY";return true;}});
 f.diagnostic.nativeCaptureStart({pngIndex:19});await flush();f.setTime(2000000000n);f.diagnostic.nativeCaptureEnd({pngIndex:19});f.calls[0]?.child.emit("close",78,null);
 const summary=await f.diagnostic.finish();
 assert.ok(!JSON.stringify(summary).includes("PRIVATE_SECRET"));
 assert.ok(f.writes.every(file=>!file.data.includes("PRIVATE_SECRET")));
});

import test from "node:test";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { sanitizeReport, reportArguments, seconds, REPORT_BYTES } from "./sanitize.mjs";
const fixture = await readFile(new URL("report.fixture.txt", import.meta.url), "utf8");
test("maintained perf report field layout yields bounded numeric module aggregates only", () => {
    const r = sanitizeReport(fixture);
    assert.equal(r.status, "parsed"); assert.equal(r.samples, 100); assert.equal(r.lost, 0);
    assert.equal(r.rows[0].module, "libvk_swiftshader.so"); assert.equal(r.rows[0].symbol, "vkQueueSubmit");
    assert.equal(r.rows[2].symbol, null); assert.equal(r.unknownSymbolSamples, 10);
    assert.ok(!JSON.stringify(r).includes("/usr/lib")); assert.ok(!JSON.stringify(r).includes("0x00007f"));
});
test("unapproved paths and symbols cannot expose credentials or job data", () => {
    const text = fixture.replace("libvk_swiftshader.so", "/private/secret-token/custom.so").replace("vkQueueSubmit", "SIGNED_URL_SECRET_TOKEN");
    const output = JSON.stringify(sanitizeReport(text));
    assert.ok(output.includes("OTHER")); assert.ok(!output.includes("secret-token")); assert.ok(!output.includes("SIGNED_URL"));
});
test("missing loss/sample schema, malformed values and caps fail closed, never invented zero", () => {
    for (const text of [fixture.replace("# Total Lost Samples: 0", "# unknown loss"), fixture.replace("70.00%;70", "999%;bad"), "arbitrary raw stderr"]) {
        const r = sanitizeReport(text); assert.equal(r.status, "unknown"); assert.equal(r.samples, null); assert.equal(r.lost, null);
    }
    assert.equal(sanitizeReport("x".repeat(REPORT_BYTES + 1)).reason, "report-byte-cap");
    assert.equal(sanitizeReport(fixture.replace("Lost Samples: 0", "Lost Samples: 3")).status, "unknown");
});
test("report is PID/window restricted with no callchain output or raw scripts", () => {
    assert.equal(seconds(1234000000001n), "1234.000000001");
    const args = reportArguments("/private/gpu.perf.data", 123, 1000000001n, 3000000002n);
    assert.equal(args[args.indexOf("--time") + 1], "1.000000001,3.000000002");
    assert.equal(args[args.indexOf("--pid") + 1], "123");
    assert.equal(args[args.indexOf("--call-graph") + 1], "none");
    assert.ok(!args.includes("script")); assert.throws(() => reportArguments("x", -1, 1n, 2n));
});


test("stock rounded K/M header displays and --time suffix are approximate, exact samples come from rows",()=>{
 for(const display of ["5K","5.88K","1M","12.34M"]){
  const text=fixture.replace("Samples: 100  of event 'cpu-clock:u'","Samples: "+display+" of event 'cpu-clock:u' (time slices: 1.000000000,3.000000000)");
  const report=sanitizeReport(text);assert.equal(report.status,"parsed");assert.equal(report.samples,100);
  assert.equal(report.headerSampleDisplay,display);assert.equal(report.declaredSamples,null);assert.equal(report.headerCountIsApproximate,true);
 }
});
test("symbol row cap retains bounded module totals with explicit omitted samples",()=>{
 const header=fixture.split(String.fromCharCode(10)).filter(l=>l.startsWith("#")).join(String.fromCharCode(10)).replace("Samples: 100", "Samples: 257");
 const rows=Array.from({length:257},(_,i)=>"0.39%;1;chrome;[.] private_symbol_"+i).join(String.fromCharCode(10));
 const r=sanitizeReport(header+String.fromCharCode(10)+rows);assert.equal(r.status,"parsed");assert.equal(r.truncated,true);assert.equal(r.rows.length,256);assert.equal(r.samples,257);assert.equal(r.omittedSamples,1);assert.deepEqual(r.moduleTotals,[{module:"chrome",samples:257}]);assert.equal(r.symbolCountsArePartial,true);
});


test("exact Reactor JIT mapping names get a fixed coarse bin, never arbitrary jit-like text",()=>{
 for(const mapping of ["swiftshader_jit","[anon:swiftshader_jit]","memfd:swiftshader_jit (deleted)","/memfd:swiftshader_jit (deleted)"]){
  const r=sanitizeReport(fixture.replace("libvk_swiftshader.so",mapping));
  assert.equal(r.rows[0].module,"SWIFTSHADER_JIT");assert.equal(r.moduleTotals.find(x=>x.module==="SWIFTSHADER_JIT").samples,70);
 }
 const r=sanitizeReport(fixture.replace("libvk_swiftshader.so","PRIVATE_OTHER_JIT_SECRET"));
 assert.equal(r.rows[0].module,"OTHER");assert.ok(!JSON.stringify(r).includes("PRIVATE_OTHER"));
});


test("actual offline perf7 output from five synthetic events supports padded headers and IPC placeholders", async()=>{
 const text=await readFile(new URL("report.synthetic-perf7.fixture.txt",import.meta.url),"utf8");
 const r=sanitizeReport(text);assert.equal(r.status,"parsed");assert.equal(r.samples,5);assert.equal(r.lost,0);
 assert.deepEqual(r.moduleTotals,[{module:"libvk_swiftshader.so",samples:5}]);assert.ok(!JSON.stringify(r).includes("0x000000"));
 const bad=text.replace("IPC   [IPC Coverage]","PRIVATE SECRET");assert.equal(sanitizeReport(bad).status,"unknown");
 const injected=text.replace("-      -", "PRIVATE_SECRET");assert.equal(sanitizeReport(injected).status,"unknown");assert.ok(!JSON.stringify(sanitizeReport(injected)).includes("PRIVATE_SECRET"));
});

import test from "node:test";
import assert from "node:assert/strict";
import { readFile, mkdtemp, rm } from "node:fs/promises";
import { execFileSync, spawnSync } from "node:child_process";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import { publicSummary, isPublicSummary, LIMITATIONS } from "./public-summary.mjs";
import { createBrowserProcessRecorder } from "../../../graphics/browser-process-recorder.mjs";
const golden = JSON.parse(await readFile(new URL("public-summary.fixture.json", import.meta.url), "utf8"));
const clone = value => JSON.parse(JSON.stringify(value));
function objectPaths(value, path = []) {
    const result = [path];
    for (const [key, child] of Object.entries(value)) if (child && typeof child === "object") result.push(...objectPaths(child, [...path, key]));
    return result;
}
const at = (value, path) => path.reduce((object, key) => object[key], value);

test("shared public fixture roundtrips and a valid partial observation stays explicit UNKNOWN", () => {
    assert.equal(isPublicSummary(golden), true); assert.deepEqual(publicSummary(golden), golden);
    assert.equal(golden.status, "unknown"); assert.equal(golden.samplesObserved, true);
    assert.equal(publicSummary(undefined).report.samples, null); assert.equal(publicSummary(undefined).samplesObserved, false);
});
test("unknown private keys at EVERY object/array level fail closed without raw output", () => {
    for (const path of objectPaths(golden)) {
        const malicious = clone(golden); at(malicious, path).rawStack = "PRIVATE_SECRET_STACK";
        assert.equal(isPublicSummary(malicious), false, path.join("."));
        const clean = publicSummary(malicious);
        assert.equal(clean.reason, "public-schema-rejected"); assert.equal(clean.samplesObserved, false);
        assert.ok(!JSON.stringify(clean).includes("PRIVATE_SECRET")); assert.equal(clean.limitations, LIMITATIONS);
    }
});
test("known string slots cannot smuggle private symbols, paths, commands, headers or limitations", () => {
    const mutations = [v=>v.reason="PRIVATE_SECRET",v=>v.window.clock="/private/SECRET",v=>v.windowCoverage="PRIVATE_SECRET",v=>v.ownedGpu.startTicks="PRIVATE_SECRET",v=>v.captureExit.signal="PRIVATE_SECRET",v=>v.report.lossScope="PRIVATE_SECRET",v=>v.report.symbolSelection="PRIVATE_SECRET",v=>v.report.rows[0].symbol="SAFE_LOOKING_BUT_NOT_APPROVED",v=>v.report.rows[0].module="/private/chrome",v=>v.report.moduleTotals[0].module="PRIVATE_SECRET",v=>v.report.headers[0].sampleDisplay="https://PRIVATE_SECRET",v=>v.limitations="PRIVATE_SECRET",v=>v.summaryFile="/private/SECRET"];
    for (const mutate of mutations) { const malicious = clone(golden); mutate(malicious); assert.equal(isPublicSummary(malicious), false); assert.ok(!JSON.stringify(publicSummary(malicious)).includes("PRIVATE_SECRET")); }
});
test("nonfinite/wrong typed identities, clocks and denied exit cannot produce trusted observations", () => {
    for (const mutate of [v=>v.ownedGpu.uid=NaN,v=>v.ownedGpu.pid=-1,v=>v.report.samples=Infinity,v=>v.window.endNs="1",v=>v.captureExit.code=78,v=>v.report.rows[0].samples=1.5]) {
        const malicious=clone(golden);mutate(malicious);assert.equal(publicSummary(malicious).samplesObserved,false);
    }
});
test("stdin CLI projects canonical JSON and --check rejects unsafe input without profiler side effects", () => {
    const cli=fileURLToPath(new URL("public-summary.mjs",import.meta.url));
    assert.deepEqual(JSON.parse(execFileSync(process.execPath,[cli,"--check"],{input:JSON.stringify(golden),encoding:"utf8"})),golden);
    const malicious=clone(golden);malicious.report.rawCommand="PRIVATE_SECRET";
    const r=spawnSync(process.execPath,[cli,"--check"],{input:JSON.stringify(malicious),encoding:"utf8"});
    assert.equal(r.status,1);assert.ok(!r.stdout.includes("PRIVATE_SECRET"));assert.equal(r.stderr,"");assert.equal(JSON.parse(r.stdout).samplesObserved,false);
});
test("all injected nested private data is absent from returned AND retained process metadata", async () => {
    const directory=await mkdtemp(join(tmpdir(),"native-codec-output-"));
    try {
        for (const path of objectPaths(golden)) {
            const malicious=clone(golden);at(malicious,path).rawStack="PRIVATE_SECRET_STACK";
            const recorder=createBrowserProcessRecorder({browserPid:100,platform:"win32",environment:{LUMYTE_BROWSER_NATIVE_DIAGNOSTIC:"1"},
                nativeDiagnosticFactory:()=>({finish:async()=>malicious,nativeCaptureStart:()=>{},nativeCaptureEnd:()=>{}})});
            await recorder.start();const metadata=await recorder.finish({retain:true,directory});
            assert.equal(metadata.nativeDiagnostic.samplesObserved,false);assert.equal(metadata.nativeError,"");
            assert.ok(!JSON.stringify(metadata).includes("PRIVATE_SECRET"));
            assert.ok(!(await readFile(join(directory,"processes.json"),"utf8")).includes("PRIVATE_SECRET"));
        }
    } finally { await rm(directory,{recursive:true,force:true}); }
});

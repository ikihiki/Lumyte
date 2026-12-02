import { resolve } from "node:path";
import { fileURLToPath } from "node:url";
export const PUBLIC_MODULES = Object.freeze(["chrome", "libvk_swiftshader.so", "libvulkan.so.1", "libc.so.6", "libpthread.so.0", "ld-linux-x86-64.so.2", "ANONYMOUS_UNKNOWN", "OTHER", "SWIFTSHADER_JIT"]);
export const PUBLIC_SYMBOLS = Object.freeze(["memcpy", "memmove", "memset", "pthread_cond_wait", "pthread_mutex_lock", "pthread_mutex_unlock", "vkQueueSubmit", "vkWaitForFences", "vkCreateGraphicsPipelines", "vkCreateShaderModule"]);
export const CLOCK = "node-hrtime/perf-mono-coarse-alignment-not-calibrated";
export const COVERAGE = "unknown-late-attachment-and-rotation-possible";
export const ATTACH_SCOPE = "sudo-launch-not-proven-perf-attach";
export const OBSERVED_EXITS = Object.freeze([0, 124, 130, 137]);
export const LIMITATIONS = "User-approved CI-only diagnostic. Root-side identity snapshots narrow but do not eliminate numeric-PID reuse races; attachment is not atomic pidfd binding. Sampling, missing future threads, stripped symbols and rotating history limit coverage. Module/JIT mapping is not compile-versus-raster proof. Raw records remain private. A rejected summary establishes no trustworthy observations, not zero CPU work.";
const reject = () => { throw Error("public-schema"); };
const reasons = new Set(["public-schema-rejected", "attachment-budget", "attachment-unavailable", "no-verified-owned-gpu", "owned-gpu-identity-changed", "ci-context-or-configuration-unavailable", "not-attached", "png19-not-observed", "terminal-budget", "samples-observed-coverage-unknown", "capture-time-bound-partial", "capture-or-report-incomplete", "capture-or-window-unavailable", "analysis-unavailable", "diagnostic-finish-unavailable", "missing-or-excess-profile-segments", "analysis-budget", "nonregular-private-profile", "raw-profile-byte-cap-or-empty", "report-byte-cap", "report-unavailable-or-budget", "no-window-samples", "missing-report", "duplicate-header", "sample-header-cap", "unrecognized-report-schema", "invalid-report-row", "missing-sample-or-loss-header", "inconsistent-sample-count", "lost-samples"]);
function object(value, allowed, required = []) {
    if (!value || typeof value !== "object" || Array.isArray(value) || ![Object.prototype, null].includes(Object.getPrototypeOf(value))) reject();
    const keys = Reflect.ownKeys(value);
    if (keys.some(key => typeof key !== "string" || !allowed.includes(key))) reject();
    for (const key of keys) { const d = Object.getOwnPropertyDescriptor(value, key); if (!d.enumerable || !("value" in d)) reject(); }
    if (required.some(key => !Object.hasOwn(value, key))) reject();
    return value;
}
function array(value, cap) {
    if (!Array.isArray(value) || Object.getPrototypeOf(value) !== Array.prototype || value.length > cap || Reflect.ownKeys(value).some(key => key !== "length" && (typeof key !== "string" || !/^[0-9]+$/.test(key) || String(Number(key)) !== key || Number(key) >= value.length))) reject();
    for (let i = 0; i < value.length; i++) { const d = Object.getOwnPropertyDescriptor(value, String(i)); if (!d || !("value" in d)) reject(); }
    return value;
}
const integer = (value, min = 0, max = Number.MAX_SAFE_INTEGER) => { if (!Number.isSafeInteger(value) || value < min || value > max) reject(); return value; };
const boolean = value => { if (typeof value !== "boolean") reject(); return value; };
const choice = (value, allowed) => { if (!allowed.includes(value)) reject(); return value; };
const nullableInt = value => value === null ? null : integer(value);
const clock = value => { if (value === null) return null; if (typeof value !== "string" || !/^[0-9]{1,24}$/.test(value)) reject(); return value; };
const reason = value => { if (!reasons.has(value)) reject(); return value; };
function row(value) {
    object(value, ["module", "symbol", "symbolHash", "samples"], ["module", "symbol", "symbolHash", "samples"]);
    if (typeof value.symbolHash !== "string" || !/^[a-f0-9]{16}$/.test(value.symbolHash)) reject();
    return { module: choice(value.module, PUBLIC_MODULES), symbol: value.symbol === null ? null : choice(value.symbol, PUBLIC_SYMBOLS), symbolHash: value.symbolHash, samples: integer(value.samples) };
}
function header(value) {
    object(value, ["sampleDisplay", "approximate", "declaredSamples"], ["sampleDisplay", "approximate", "declaredSamples"]);
    if (typeof value.sampleDisplay !== "string" || value.sampleDisplay.length > 24 || !/^[0-9]+(?:[.][0-9]+)?[KMGTP]?$/.test(value.sampleDisplay)) reject();
    const approximate = boolean(value.approximate), declaredSamples = nullableInt(value.declaredSamples);
    if (!approximate && (declaredSamples === null || !/^[0-9]+$/.test(value.sampleDisplay) || Number(value.sampleDisplay) !== declaredSamples)) reject();
    return { sampleDisplay: value.sampleDisplay, approximate, declaredSamples };
}
function report(value) {
    const allowed = ["status", "reason", "samples", "lost", "headers", "unknownSymbolSamples", "rows", "moduleTotals", "omittedSamples", "truncated", "symbolCountsArePartial", "symbolSelection", "segments", "lossScope", "declaredSamples", "headerSampleDisplay", "headerCountIsApproximate", "sampleCountSource"];
    object(value, allowed, ["status"]);
    const status = choice(value.status, ["parsed", "unknown", "empty-window"]);
    const result = { status };
    if (Object.hasOwn(value, "reason")) result.reason = value.reason === null ? null : reason(value.reason);
    for (const key of ["samples", "lost", "unknownSymbolSamples", "omittedSamples", "declaredSamples"]) if (Object.hasOwn(value, key)) result[key] = nullableInt(value[key]);
    if (Object.hasOwn(value, "headers")) result.headers = array(value.headers, 3).map(header);
    if (Object.hasOwn(value, "headerSampleDisplay") || Object.hasOwn(value, "headerCountIsApproximate")) {
        const h = header({ sampleDisplay: value.headerSampleDisplay, approximate: value.headerCountIsApproximate, declaredSamples: value.declaredSamples });
        result.headerSampleDisplay = h.sampleDisplay; result.headerCountIsApproximate = h.approximate;
    }
    if (Object.hasOwn(value, "sampleCountSource")) result.sampleCountSource = choice(value.sampleCountSource, ["sum-of-integer-window-row-counts"]);
    if (Object.hasOwn(value, "lossScope")) result.lossScope = choice(value.lossScope, ["capture-file-not-proven-window-local", "all-retained-segments-not-proven-window-local"]);
    if (Object.hasOwn(value, "rows")) result.rows = array(value.rows, 256).map(row);
    if (Object.hasOwn(value, "moduleTotals")) {
        const seen = new Set();
        result.moduleTotals = array(value.moduleTotals, PUBLIC_MODULES.length).map(item => {
            object(item, ["module", "samples"], ["module", "samples"]);
            const module = choice(item.module, PUBLIC_MODULES); if (seen.has(module)) reject(); seen.add(module);
            return { module, samples: integer(item.samples) };
        });
    }
    for (const key of ["truncated", "symbolCountsArePartial"]) if (Object.hasOwn(value, key)) result[key] = boolean(value[key]);
    if (Object.hasOwn(value, "symbolSelection")) result.symbolSelection = choice(value.symbolSelection, ["first-256-distinct-symbols-not-global-top", "bounded-first-distinct-not-global-top"]);
    if (Object.hasOwn(value, "segments")) result.segments = integer(value.segments, 1, 3);
    if (status === "parsed") {
        if (!result.samples || result.lost !== 0 || !result.rows || !result.moduleTotals || result.omittedSamples === null || result.omittedSamples === undefined) reject();
        if (result.moduleTotals.reduce((n, r) => n + r.samples, 0) !== result.samples || result.rows.reduce((n, r) => n + r.samples, 0) + result.omittedSamples !== result.samples) reject();
    }
    return result;
}
function exit(value) {
    object(value, ["code", "signal", "error", "status", "reason"]);
    if (Object.hasOwn(value, "status")) {
        object(value, ["status", "reason"], ["status", "reason"]);
        return { status: choice(value.status, ["unknown"]), reason: choice(value.reason, ["terminal-budget"]) };
    }
    object(value, ["code", "signal", "error"], ["code", "signal"]);
    const result = { code: value.code === null ? null : integer(value.code, 0, 255), signal: choice(value.signal, [null, "SIGINT", "SIGTERM", "SIGKILL"]) };
    if (Object.hasOwn(value, "error")) result.error = choice(value.error, ["launch-error"]);
    return result;
}
function decode(value) {
    const allowed = ["diagnosticOnly", "approvedCiSudoOnly", "rawExport", "pngIndex", "attempted", "status", "reason", "samplesObserved", "requestId", "window", "attachTimestampScope", "windowCoverage", "attachNs", "delayNs", "ownedGpu", "limitations", "captureExit", "report", "cleanup", "summaryFile"];
    object(value, allowed, ["diagnosticOnly", "approvedCiSudoOnly", "rawExport", "pngIndex", "attempted", "status", "reason", "samplesObserved", "requestId", "window", "attachTimestampScope", "windowCoverage", "attachNs", "delayNs", "ownedGpu", "limitations"]);
    if (value.diagnosticOnly !== true || value.approvedCiSudoOnly !== true || value.rawExport !== false || value.pngIndex !== 19 || value.limitations !== LIMITATIONS) reject();
    object(value.window, ["clock", "startNs", "endNs"], ["clock", "startNs", "endNs"]);
    const startNs = clock(value.window.startNs), endNs = clock(value.window.endNs), attachNs = clock(value.attachNs), delayNs = clock(value.delayNs);
    if (startNs !== null && endNs !== null && BigInt(endNs) < BigInt(startNs)) reject();
    if (attachNs !== null && (startNs === null || delayNs === null || BigInt(attachNs) < BigInt(startNs) || BigInt(attachNs) - BigInt(startNs) !== BigInt(delayNs) || (endNs !== null && BigInt(attachNs) > BigInt(endNs)))) reject();
    const attempted = value.attempted === null && value.reason === "public-schema-rejected" ? null : boolean(value.attempted);
    const result = { diagnosticOnly: true, approvedCiSudoOnly: true, rawExport: false, pngIndex: 19, attempted,
        status: choice(value.status, ["unknown"]), reason: reason(value.reason), samplesObserved: boolean(value.samplesObserved),
        requestId: value.requestId === null ? null : integer(value.requestId, 1, 2147483647),
        window: { clock: choice(value.window.clock, [CLOCK]), startNs, endNs },
        attachTimestampScope: choice(value.attachTimestampScope, [ATTACH_SCOPE]), windowCoverage: choice(value.windowCoverage, [COVERAGE]), attachNs, delayNs, ownedGpu: null, limitations: LIMITATIONS };
    if (value.ownedGpu !== null) {
        object(value.ownedGpu, ["pid", "startTicks", "uid", "ancestryVerified", "executableVerified", "namespaceVerified"], ["pid", "startTicks", "uid", "ancestryVerified", "executableVerified", "namespaceVerified"]);
        const owned = value.ownedGpu;
        result.ownedGpu = { pid: integer(owned.pid, 1, 2147483647), startTicks: clock(owned.startTicks), uid: integer(owned.uid, 1, 2147483647), ancestryVerified: boolean(owned.ancestryVerified), executableVerified: boolean(owned.executableVerified), namespaceVerified: boolean(owned.namespaceVerified) };
        if (result.ownedGpu.startTicks === null) reject();
    }
    if (Object.hasOwn(value, "captureExit")) result.captureExit = exit(value.captureExit);
    if (Object.hasOwn(value, "report")) result.report = report(value.report);
    if (Object.hasOwn(value, "cleanup")) result.cleanup = choice(value.cleanup, ["private-analysis-cleanup-deferred", "private-cleanup-pending", "private-cleanup-unavailable"]);
    if (Object.hasOwn(value, "summaryFile")) result.summaryFile = choice(value.summaryFile, ["unavailable"]);
    if (result.samplesObserved && (!result.attempted || !result.ownedGpu || !result.ownedGpu.ancestryVerified || !result.ownedGpu.executableVerified || !result.ownedGpu.namespaceVerified || startNs === null || endNs === null || !result.report || result.report.status !== "parsed" || !result.report.samples || result.captureExit?.error || !OBSERVED_EXITS.includes(result.captureExit?.code))) reject();
    if (Buffer.byteLength(JSON.stringify(result)) > 1024 * 1024) reject();
    return result;
}
export function rejectedSummary() {
    return { diagnosticOnly: true, approvedCiSudoOnly: true, rawExport: false, pngIndex: 19, attempted: null, status: "unknown", reason: "public-schema-rejected", samplesObserved: false, requestId: null,
        window: { clock: CLOCK, startNs: null, endNs: null }, attachTimestampScope: ATTACH_SCOPE, windowCoverage: COVERAGE, attachNs: null, delayNs: null, ownedGpu: null, limitations: LIMITATIONS,
        report: { status: "unknown", reason: "public-schema-rejected", samples: null, lost: null, rows: [], moduleTotals: [], omittedSamples: null, truncated: true } };
}
export function publicSummary(value) { try { return decode(value); } catch { return rejectedSummary(); } }
export function isPublicSummary(value) { try { decode(value); return true; } catch { return false; } }
if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
    let bytes = 0; const chunks = [];
    for await (const chunk of process.stdin) { bytes += chunk.length; if (bytes <= 1024 * 1024) chunks.push(chunk); }
    let value; try { if (bytes > 1024 * 1024) reject(); value = JSON.parse(Buffer.concat(chunks).toString("utf8")); } catch {}
    const valid = isPublicSummary(value);
    process.stdout.write(JSON.stringify(publicSummary(value)) + String.fromCharCode(10));
    if (process.argv.includes("--check") && !valid) process.exitCode = 1;
}

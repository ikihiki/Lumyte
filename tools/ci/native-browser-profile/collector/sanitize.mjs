import { createHash } from "node:crypto";
import { basename } from "node:path";
import { PUBLIC_SYMBOLS, PUBLIC_MODULES } from "./public-summary.mjs";
export const REPORT_BYTES = 1024 * 1024, MAX_ROWS = 256;
const symbols = new Set(PUBLIC_SYMBOLS);
const modules = new Set(PUBLIC_MODULES.filter(name => name !== "SWIFTSHADER_JIT"));
const jitMappings = new Set(["swiftshader_jit", "[anon:swiftshader_jit]", "memfd:swiftshader_jit (deleted)", "/memfd:swiftshader_jit (deleted)"]);
const unknown = reason => ({ status: "unknown", reason, rows: [], samples: null, lost: null, moduleTotals: [], omittedSamples: null, truncated: false });
export function seconds(ns) {
    const value = BigInt(ns);
    if (value < 0n) throw Error("invalid-clock");
    return (value / 1000000000n).toString() + "." + (value % 1000000000n).toString().padStart(9, "0");
}
export function reportArguments(file, pid, startNs, endNs) {
    if (!Number.isSafeInteger(pid) || pid <= 0 || BigInt(endNs) <= BigInt(startNs)) throw Error("invalid-window");
    return ["report", "--stdio", "--stdio-color", "never", "--no-children", "--call-graph", "none", "--no-demangle",
        "--percent-limit", "0", "--sort", "dso,symbol", "--field-separator", ";", "--fields", "overhead,sample,dso,symbol", "--pid", String(pid),
        "--time", seconds(startNs) + "," + seconds(endNs), "--input", file];
}
// Narrow maintained perf-report --stdio -F overhead,sample,dso,symbol -t ';'.
// Any unexpected row/header fails closed. Raw stdout never appears in results.
export function sanitizeReport(text) {
    if (typeof text !== "string") return unknown("missing-report");
    if (Buffer.byteLength(text) > REPORT_BYTES) return { ...unknown("report-byte-cap"), truncated: true };
    let lost = null, declaredSamples = null, headerSampleDisplay = null, sawColumns = false, columnCount = 0, samples = 0, unknownSamples = 0;
    const aggregates = new Map(), moduleTotals = new Map();
    let omittedSamples = 0;
    for (const raw of text.split(String.fromCharCode(10))) {
        const line = raw.trim();
        if (!line) continue;
        if (line.startsWith("#")) {
            const lostMatch = /^# Total Lost Samples: ([0-9]+)$/.exec(line);
            const countMatch = /^# Samples: ([0-9]+(?:[.][0-9]+)?[KMGTP]?) +of event 'cpu-clock:u'(?: [(]time slices: [0-9., ]+[)])?$/.exec(line);
            if (lostMatch) { if (lost !== null) return unknown("duplicate-header"); lost = Number(lostMatch[1]); }
            if (countMatch) {
                if (headerSampleDisplay !== null) return unknown("duplicate-header");
                if (countMatch[1].length > 24) return unknown("sample-header-cap");
                headerSampleDisplay = countMatch[1];
                declaredSamples = /^[0-9]+$/.test(headerSampleDisplay) ? Number(headerSampleDisplay) : null;
            }
            const names = line.slice(1).trim().split(";").map(value => value.trim().replace(/\s+/g, " "));
            if (names.slice(0, 4).join(";") === "Overhead;Samples;Shared Object;Symbol") {
                if (names.length !== 4 && !(names.length === 5 && names[4] === "IPC [IPC Coverage]")) return unknown("unrecognized-report-schema");
                if (sawColumns) return unknown("duplicate-header");
                sawColumns = true; columnCount = names.length;
            }
            continue;
        }
        const columns = line.split(";");
        if (!sawColumns || columns.length !== columnCount) return unknown("unrecognized-report-schema");
        if (columnCount === 5 && !/^-\s+-$/.test(columns[4].trim())) return unknown("unrecognized-report-schema");
        const [percent, count, rawModule, rawSymbol] = columns.slice(0, 4).map(x => x.trim());
        if (!/^[0-9]+(?:[.][0-9]+)?%$/.test(percent) || Number(percent.slice(0, -1)) > 100 || !/^[0-9]+$/.test(count)) return unknown("invalid-report-row");
        const n = Number(count);
        if (!Number.isSafeInteger(n) || n > 100000000 || !rawModule || !rawSymbol || rawSymbol.length > 4096) return unknown("invalid-report-row");
        const name = basename(rawModule);
        const module = jitMappings.has(rawModule) ? "SWIFTSHADER_JIT" : modules.has(name) ? name : /unknown|anon/i.test(name) ? "ANONYMOUS_UNKNOWN" : "OTHER";
        const symbol = rawSymbol.replace(/^\[[.kguH]\] */, "");
        const symbolHash = createHash("sha256").update(symbol).digest("hex").slice(0, 16);
        const approvedSymbol = symbols.has(symbol) ? symbol : null;
        const key = module + ":" + symbolHash;
        samples += n;
        moduleTotals.set(module, (moduleTotals.get(module) ?? 0) + n);
        if (module === "ANONYMOUS_UNKNOWN" || !approvedSymbol) unknownSamples += n;
        if (!aggregates.has(key) && aggregates.size >= MAX_ROWS) { omittedSamples += n; continue; }
        const row = aggregates.get(key) ?? { module, symbol: approvedSymbol, symbolHash, samples: 0 };
        row.samples += n; aggregates.set(key, row);
    }
    if (!sawColumns || !Number.isSafeInteger(lost) || headerSampleDisplay === null || (declaredSamples !== null && !Number.isSafeInteger(declaredSamples))) return unknown("missing-sample-or-loss-header");
    if (declaredSamples !== null && samples > declaredSamples) return unknown("inconsistent-sample-count");
    if (!Number.isSafeInteger(samples) || (!samples && headerSampleDisplay !== "0")) return unknown("no-window-samples");
    return { status: lost === 0 ? (samples ? "parsed" : "empty-window") : "unknown", reason: lost === 0 ? null : "lost-samples", samples, declaredSamples,
        headerSampleDisplay, headerCountIsApproximate: declaredSamples === null, sampleCountSource: "sum-of-integer-window-row-counts",
        lost, lossScope: "capture-file-not-proven-window-local", unknownSymbolSamples: unknownSamples,
        rows: [...aggregates.values()].sort((a, b) => b.samples - a.samples),
        moduleTotals: [...moduleTotals].map(([module, samples]) => ({ module, samples })), omittedSamples, truncated: omittedSamples > 0,
        symbolSelection: "first-256-distinct-symbols-not-global-top", symbolCountsArePartial: omittedSamples > 0 };
}

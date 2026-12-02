import { spawn } from "node:child_process";
import { mkdtemp, chmod, rm, mkdir, writeFile, readdir, lstat, realpath, readFile } from "node:fs/promises";
import { dirname, join, resolve, basename } from "node:path";
import { fileURLToPath } from "node:url";
import { createHash } from "node:crypto";
import { reportArguments, sanitizeReport, REPORT_BYTES, MAX_ROWS } from "./sanitize.mjs";
import { publicSummary, LIMITATIONS, OBSERVED_EXITS } from "./public-summary.mjs";
const RAW_CAP = 64 * 1024 * 1024;
const unknown = reason => ({ status: "unknown", reason });
const within = (path, root) => path.startsWith(root + "/");
export async function validateTrustedTools(perfPath, { canonical = realpath, info = lstat } = {}) {
    const perf = await canonical(perfPath);
    if (!(perf.startsWith("/usr/lib/linux-tools/") || perf.startsWith("/usr/lib/linux-tools-")) || basename(perf) !== "perf") throw Error("untrusted-tool");
    for (const file of [perf, "/usr/bin/timeout", "/usr/bin/sudo", "/usr/bin/python3"]) {
        let path = await canonical(file);
        const leaf = await info(path);
        if (!leaf.isFile() || leaf.uid !== 0 || (leaf.mode & 0o022)) throw Error("untrusted-tool");
        for (path = dirname(path);; path = dirname(path)) {
            const parent = await info(path);
            if (!parent.isDirectory() || parent.uid !== 0 || (parent.mode & 0o022)) throw Error("untrusted-tool-parent");
            if (path === "/") break;
        }
    }
    return perf;
}
function terminal(child) {
    return new Promise(resolve => {
        child.once("error", () => resolve({ code: null, signal: null, error: "launch-error" }));
        child.once("close", (code, signal) => resolve({ code: Number.isInteger(code) ? code : null,
            signal: ["SIGINT", "SIGTERM", "SIGKILL"].includes(signal) ? signal : null }));
    });
}
async function bounded(promise, ms) {
    let timer;
    try { return await Promise.race([promise, new Promise(resolve => { timer = setTimeout(() => resolve(null), Math.max(1, ms)); })]); }
    finally { clearTimeout(timer); }
}
const ROOT_LAUNCHER = fileURLToPath(new URL("root_launcher.py", import.meta.url));
export function recordArguments() {
    return ["-n", "/usr/bin/timeout", "--signal=INT", "--kill-after=2s", "90s", "/usr/bin/python3", "-I", "-B", "-S", ROOT_LAUNCHER];
}
async function launcherDigest() {
    const code = await readFile(ROOT_LAUNCHER);
    if (code.length > 65536) throw Error("launcher-cap");
    return createHash("sha256").update(code).digest("hex");
}
function rootProof(owned, perf, privateRoot, digest, environment) {
    if (!Number.isSafeInteger(owned.pid) || owned.pid <= 0 || !Number.isSafeInteger(owned.uid) || owned.uid <= 0 || typeof owned.startTicks !== "string" || !/^[0-9]{1,24}$/.test(owned.startTicks) || typeof digest !== "string" || !/^[a-f0-9]{64}$/.test(digest)) throw Error("invalid-root-proof");
    if (!Array.isArray(owned.ancestry) || owned.ancestry.length < 2 || owned.ancestry.length > 32 || !/^mnt:[\[][0-9]{1,20}[\]]$/.test(owned.mountNamespace)) throw Error("invalid-root-proof");
    const ancestry = owned.ancestry.map(item => {
        if (!Number.isSafeInteger(item.pid) || item.pid <= 0 || !Number.isSafeInteger(item.ppid) || item.ppid <= 0 || !/^[0-9]{1,24}$/.test(item.startTicks) || typeof item.executable !== "string" || !item.executable.startsWith("/")) throw Error("invalid-root-proof");
        return { pid: item.pid, ppid: item.ppid, startTicks: item.startTicks, executable: item.executable };
    });
    const browser = ancestry[0], gpu = ancestry.at(-1);
    if (gpu.pid !== owned.pid || gpu.startTicks !== owned.startTicks || gpu.executable !== owned.executable) throw Error("invalid-root-proof");
    const value = { version: 1, context: { ci: environment.GITHUB_ACTIONS === "true", repository: environment.GITHUB_REPOSITORY, ref: environment.GITHUB_REF,
        workspace: environment.GITHUB_WORKSPACE, runnerTemp: environment.RUNNER_TEMP, sourceSha: environment.GITHUB_SHA, launcherSha256: digest },
        perf, privateRoot, browser: { pid: browser.pid, startTicks: browser.startTicks, executable: browser.executable },
        gpu: { pid: owned.pid, startTicks: owned.startTicks, uid: owned.uid, executable: owned.executable, type: "gpu-process" }, ancestry, namespace: owned.mountNamespace };
    const text = JSON.stringify(value);
    if (Buffer.byteLength(text) > 65536) throw Error("root-proof-cap");
    return text;
}
export function createNativeDiagnostic({ environment = process.env, discover, verify, launch = spawn,
    validate = validateTrustedTools, digest = launcherDigest, nowNs = () => process.hrtime.bigint(), attachBudgetMs = 2000, finishBudgetMs = 95000,
    files = { mkdtemp, chmod, rm, mkdir, writeFile, readdir, lstat } } = {}) {
    const enabled = environment.LUMYTE_BROWSER_NATIVE_DIAGNOSTIC === "1";
    let attempted = false, closed = false, windowEnd, windowStart, requestId, attachNs, pid, proof, privateSpool, child, done, setup;
    let setupClosed = false, failure, cleanupDeferred = false, finalPromise, attachTimer, analysisTerminal;
    const temp = environment.RUNNER_TEMP ? resolve(environment.RUNNER_TEMP) : null;
    const summaryRoot = environment.LUMYTE_BROWSER_NATIVE_SUMMARY_ROOT ? resolve(environment.LUMYTE_BROWSER_NATIVE_SUMMARY_ROOT) : null;
    const validContext = enabled && environment.GITHUB_ACTIONS === "true" && environment.GITHUB_REPOSITORY === "ikihiki/Lumyte"
        && environment.GITHUB_REF === "refs/heads/diag/browser-native-profile-20261202"
        && temp && summaryRoot && within(summaryRoot, temp) && environment.LUMYTE_BROWSER_PERF
        && environment.GITHUB_WORKSPACE && /^[a-f0-9]{40}$/.test(environment.GITHUB_SHA ?? "");
    const env = { PATH: "/usr/sbin:/usr/bin:/sbin:/bin", DEBUGINFOD_URLS: "", LC_ALL: "C", LANG: "C" };
    async function cleanup(path) {
        if (!path) return;
        await files.rm(path, { recursive: true, force: true });
    }
    async function attach() {
        let localSpool;
        try {
            const perf = await validate(environment.LUMYTE_BROWSER_PERF);
            if (closed || setupClosed || windowEnd) return;
            const owned = await discover();
            if (!owned || owned.type !== "gpu-process" || !Number.isSafeInteger(owned.pid) || !Number.isSafeInteger(owned.uid) || owned.uid <= 0 || !/^[0-9]+$/.test(owned.startTicks)) { failure = "no-verified-owned-gpu"; return; }
            if (closed || setupClosed || windowEnd) return;
            localSpool = await files.mkdtemp(join(temp, "lumyte-private-native-"));
            if (closed || setupClosed || windowEnd) return;
            if (!within(resolve(localSpool), temp) || within(summaryRoot, resolve(localSpool)) || within(resolve(localSpool), summaryRoot) || resolve(localSpool) === summaryRoot) throw Error("private-path");
            await files.chmod(localSpool, 0o700);
            if (closed || setupClosed || windowEnd) return;
            const launcherHash = await digest();
            if (closed || setupClosed || windowEnd) return;
            if (await verify(owned) !== true) { failure = "owned-gpu-identity-changed"; return; }
            if (closed || setupClosed || windowEnd) return;
            const identityProof = rootProof(owned, perf, localSpool, launcherHash, environment);
            const launched = launch("/usr/bin/sudo", recordArguments(),
                { stdio: ["pipe", "ignore", "ignore"], env });
            privateSpool = localSpool; localSpool = undefined;
            child = launched; done = terminal(child); proof = owned; pid = owned.pid; attachNs = nowNs().toString();
            child.stdin?.on("error", () => {}); child.stdin?.end(identityProof);
        } catch { failure = "attachment-unavailable"; }
        finally {
            clearTimeout(attachTimer);
            if (localSpool) await cleanup(localSpool).catch(() => {});
        }
    }
    function nativeCaptureStart(context) {
        if (!enabled || attempted || closed || context?.pngIndex !== 19) return;
        attempted = true; windowStart = nowNs().toString();
        requestId = Number.isSafeInteger(context.requestId) ? context.requestId : null;
        if (!validContext) { failure = "ci-context-or-configuration-unavailable"; return; }
        attachTimer = setTimeout(() => { setupClosed = true; failure ??= "attachment-budget"; }, Math.min(2000, attachBudgetMs));
        setup = attach(); setup.catch(() => {});
    }
    function nativeCaptureEnd(context) {
        if (!attempted || windowEnd || context?.pngIndex !== 19) return;
        windowEnd = nowNs().toString(); setupClosed = true; clearTimeout(attachTimer);
    }
    async function analyze(perf, deadline) {
        const names = (await files.readdir(privateSpool)).filter(n => /^gpu[.]perf[.]data(?:[.-][0-9]+)?$/.test(n)).sort();
        if (!names.length || names.length > 3) return unknown("missing-or-excess-profile-segments");
        let bytes = 0;
        for (const name of names) {
            if (Date.now() >= deadline) return unknown("analysis-budget");
            const s = await files.lstat(join(privateSpool, name));
            if (!s.isFile() || s.isSymbolicLink() || !Number.isSafeInteger(s.size) || s.size < 0) return unknown("nonregular-private-profile");
            bytes += s.size;
        }
        if (!bytes || bytes > RAW_CAP) return unknown("raw-profile-byte-cap-or-empty");
        const reports = [];
        for (const name of names) {
            const remaining = deadline - Date.now();
            if (remaining <= 2100) return unknown("analysis-budget");
            const seconds = Math.max(1, Math.min(15, Math.floor((remaining - 2000) / 1000)));
            const args = ["-n", "/usr/bin/timeout", "--signal=INT", "--kill-after=2s", seconds + "s", perf,
                ...reportArguments(join(privateSpool, name), pid, windowStart, windowEnd)];
            const report = launch("/usr/bin/sudo", args, { stdio: ["ignore", "pipe", "ignore"], env });
            let count = 0, overflow = false; const chunks = [];
            report.stdout?.on("data", data => {
                count += data.length;
                if (count <= REPORT_BYTES) chunks.push(Buffer.from(data)); else overflow = true;
            });
            analysisTerminal = terminal(report);
            const exit = await bounded(analysisTerminal, remaining - 100);
            if (exit) analysisTerminal = undefined;
            if (!exit || exit.code !== 0 || exit.error || overflow) return unknown(overflow ? "report-byte-cap" : "report-unavailable-or-budget");
            const parsed = sanitizeReport(Buffer.concat(chunks).toString("utf8"));
            reports.push(parsed);
        }
        const aggregate = new Map(), moduleTotals = new Map(); let samples = 0, lost = 0, unknownSymbolSamples = 0, omittedSamples = 0;
        for (const report of reports) {
            if (report.status !== "parsed" && report.status !== "empty-window") return report;
            samples += report.samples; lost += report.lost; unknownSymbolSamples += report.unknownSymbolSamples; omittedSamples += report.omittedSamples;
            for (const row of report.moduleTotals) moduleTotals.set(row.module, (moduleTotals.get(row.module) ?? 0) + row.samples);
            for (const row of report.rows) {
                const key = row.module + ":" + row.symbolHash;
                if (!aggregate.has(key) && aggregate.size >= MAX_ROWS) { omittedSamples += row.samples; continue; }
                const value = aggregate.get(key) ?? { ...row, samples: 0 }; value.samples += row.samples; aggregate.set(key, value);
            }
        }
        if (!samples) return unknown("no-window-samples");
        return { status: "parsed", samples, lost, headers: reports.map(report => ({ sampleDisplay: report.headerSampleDisplay, approximate: report.headerCountIsApproximate, declaredSamples: report.declaredSamples })), lossScope: "all-retained-segments-not-proven-window-local", unknownSymbolSamples,
            rows: [...aggregate.values()].sort((a, b) => b.samples - a.samples), moduleTotals: [...moduleTotals].map(([module, samples]) => ({ module, samples })),
            omittedSamples, truncated: omittedSamples > 0, symbolCountsArePartial: omittedSamples > 0, symbolSelection: "bounded-first-distinct-not-global-top", segments: reports.length };
    }
    async function finalize() {
        closed = true; setupClosed = true; clearTimeout(attachTimer);
        const elapsedSinceWindowEnd = windowEnd ? Math.max(0, Number((nowNs() - BigInt(windowEnd)) / 1000000n)) : 0;
        const deadline = Date.now() + Math.max(0, Math.min(95000, finishBudgetMs) - elapsedSinceWindowEnd);
        const result = { diagnosticOnly: true, approvedCiSudoOnly: true, rawExport: false, pngIndex: 19, attempted,
            status: "unknown", samplesObserved: false, reason: failure ?? (attempted ? "not-attached" : "png19-not-observed"),
            requestId: requestId ?? null, window: { clock: "node-hrtime/perf-mono-coarse-alignment-not-calibrated", startNs: windowStart ?? null, endNs: windowEnd ?? null },
            attachTimestampScope: "sudo-launch-not-proven-perf-attach", windowCoverage: "unknown-late-attachment-and-rotation-possible",
            attachNs: attachNs ?? null, delayNs: attachNs && windowStart ? (BigInt(attachNs) - BigInt(windowStart)).toString() : null,
            ownedGpu: proof ? { pid, startTicks: proof.startTicks, uid: proof.uid, ancestryVerified: true, executableVerified: true, namespaceVerified: true } : null,
            limitations: LIMITATIONS };
        try {
            if (done) {
                const exit = await bounded(done, Math.max(1, deadline - Date.now() - 500));
                result.captureExit = exit ?? unknown("terminal-budget");
                if (!exit) {
                    result.reason = "terminal-budget"; cleanupDeferred = true;
                    done.finally(() => cleanup(privateSpool).catch(() => {}));
                } else if (windowStart && windowEnd && BigInt(windowEnd) > BigInt(windowStart) && !exit.error) {
                    const perf = await bounded(validate(environment.LUMYTE_BROWSER_PERF), deadline - Date.now());
                    const report = perf && Date.now() < deadline ? await bounded(analyze(perf, deadline), deadline - Date.now()) : null;
                    result.report = report ?? unknown("analysis-budget");
                    const complete = exit.code === 0 && result.report.status === "parsed";
                    result.samplesObserved = result.report.status === "parsed" && result.report.samples > 0 && OBSERVED_EXITS.includes(exit.code) && !exit.error;
                    result.status = "unknown";
                    result.reason = complete ? "samples-observed-coverage-unknown" : exit.code === 124 || exit.code === 137 ? "capture-time-bound-partial" : "capture-or-report-incomplete";
                } else result.reason = "capture-or-window-unavailable";
            } else if (setup) {
                // Attachment already in flight can finish cleanup, never launch after closed.
                setup.finally(() => {}).catch(() => {});
            }
        } catch { result.reason = "analysis-unavailable"; }
        finally {
            if (privateSpool && !cleanupDeferred) {
                if (analysisTerminal) {
                    cleanupDeferred = true; result.cleanup = "private-analysis-cleanup-deferred";
                    analysisTerminal.finally(() => cleanup(privateSpool).catch(() => {}));
                } else {
                    const cleaned = await bounded(cleanup(privateSpool).then(() => true, () => false), deadline - Date.now());
                    if (cleaned !== true) result.cleanup = cleaned === null ? "private-cleanup-pending" : "private-cleanup-unavailable";
                }
            }
        }
        let published = publicSummary(result);
        if (validContext && Date.now() < deadline) {
            try {
                if (Buffer.byteLength(JSON.stringify(published)) > REPORT_BYTES) throw Error("summary-cap");
                const made = await bounded(files.mkdir(summaryRoot, { recursive: true, mode: 0o700 }).then(() => true), deadline - Date.now());
                if (!made || Date.now() >= deadline) throw Error("summary-budget");
                const saved = await bounded(files.writeFile(join(summaryRoot, "native-profile-summary.json"), JSON.stringify(published), { flag: "wx", mode: 0o600 }).then(() => true), deadline - Date.now());
                if (!saved) throw Error("summary-budget");
            } catch { published = publicSummary({ ...published, summaryFile: "unavailable" }); }
        }
        return publicSummary(published);
    }
    return { nativeCaptureStart, nativeCaptureEnd, finish() { return finalPromise ??= finalize().catch(() => publicSummary(undefined)); } };
}

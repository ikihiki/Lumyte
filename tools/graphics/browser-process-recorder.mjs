import { readFile, readdir, readlink, mkdtemp, mkdir, writeFile, stat, copyFile, rm, chmod, truncate } from "node:fs/promises";
import { spawn, spawnSync } from "node:child_process";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { createBrowserHostEvidence } from "./browser-host-evidence.mjs";
import { boundedText } from "./browser-cgroup.mjs";
import { createNativeDiagnostic } from "../ci/native-browser-profile/collector/controller.mjs";
import { publicSummary } from "../ci/native-browser-profile/collector/public-summary.mjs";

export function parseProcessStat(text) {
    const end = text.lastIndexOf(")");
    if (end < 0) throw new Error("invalid-stat");
    const fields = text.slice(end + 2).trim().split(/\s+/);
    return { state: fields[0], ppid: Number(fields[1]), userTicks: Number(fields[11]), systemTicks: Number(fields[12]), threads: Number(fields[17]), startTicks: fields[19] };
}
export function createBrowserProcessRecorder({ browserPid, environment = process.env, platform = process.platform,
    read = readFile, list = readdir, link = readlink, launch = spawn, now = () => performance.now(),
    intervalMs = 1000, maxSamples = 120, maxProcesses = 8, maxThreads = 16,
    signalGroup = (pid, signal) => process.kill(-pid, signal), stopGraceMs = 1500, hostEvidenceOptions = {},
    spoolCreate = mkdtemp, spoolChmod = chmod, spoolRemove = rm, nativeDiagnosticOptions = {}, nativeDiagnosticFactory = createNativeDiagnostic } = {}) {
    let timer, pending, ended = false, rootIdentity, browserSnapshot, executable, spool, perf, perfDone, perfStopped = false, nativeAttempted = false;
    let unavailable, dropped = 0, nativeStatus = "not-started", nativeError = "", nativeBytes = 0;
    const samples = [], identities = new Map();
    const clocks = platform === "linux" ? spawnSync("getconf", ["CLK_TCK"], { encoding: "utf8", timeout: 500 }) : {};
    const clockTicks = Number(clocks.stdout?.trim()) || null;
    const boundedRead = async (path, limit = 65536) => { const value = await read(path, "utf8"); if (value.length > limit) throw new Error("oversized-proc"); return value; };
    const processStat = async pid => {
        if ((environment.LUMYTE_BROWSER_HOST_EVIDENCE === "1" || environment.LUMYTE_BROWSER_NATIVE_DIAGNOSTIC === "1") && ended) throw Error("diagnostic-ended");
        return parseProcessStat(await boundedRead('/proc/' + pid + '/stat', 4096));
    };
    const hostEnabled = environment.LUMYTE_BROWSER_HOST_EVIDENCE === "1";
    const diagnosticEnabled = environment.LUMYTE_BROWSER_NATIVE_DIAGNOSTIC === "1";
    const ownershipEnabled = hostEnabled || diagnosticEnabled;
    async function verifyOwnedIdentity(item) {
        const root = await processStat(browserPid);
        if (root.startTicks !== rootIdentity || await link('/proc/' + browserPid + '/exe') !== executable) return false;
        const current = await processStat(item.pid);
        for (const ancestor of item.ancestry ?? []) {
            const info = await processStat(ancestor.pid);
            if (info.startTicks !== ancestor.startTicks || info.ppid !== ancestor.ppid
                || await link('/proc/' + ancestor.pid + '/exe') !== ancestor.executable) return false;
        }
        const namespace = await link('/proc/' + item.pid + '/ns/mnt');
        if (namespace !== await link('/proc/self/ns/mnt')) return false;
        return current.startTicks === item.startTicks && current.ppid === item.ppid
            && await link('/proc/' + item.pid + '/exe') === executable;
    }
    const hostEvidence = hostEnabled ? createBrowserHostEvidence({
        environment, list, maxSamples, maxProcesses,
        evict: () => {
            if (!samples.length) return false;
            const old = samples.shift(); hostEvidence.release(old.hostEvidence); dropped++;
            return true;
        },
        read: read === readFile ? boundedText : async (path, cap) => {
            try {
                const value = await read(path, "utf8");
                return Buffer.byteLength(value) <= cap ? { status: "known", value, reason: null }
                    : { status: "unknown", value: null, reason: "byte-cap" };
            } catch { return { status: "unknown", value: null, reason: "read-unavailable" }; }
        },
        verify: verifyOwnedIdentity, ...hostEvidenceOptions
    }) : undefined;
    async function ownedProcesses() {
        const root = await processStat(browserPid);
        if (root.startTicks !== rootIdentity) throw new Error("browser-exited-or-pid-reused");
        const queue = [browserPid], seen = new Set(queue), result = [];
        const ancestry = ownershipEnabled ? new Map([[browserPid, [{ pid: browserPid, ...root, executable }]]]) : undefined;
        while (queue.length && seen.size <= 64) {
            const parent = queue.shift();
            const tids = (await list('/proc/' + parent + '/task').catch(() => [])).slice(0, 128);
            for (const tid of tids) {
                const children = await boundedRead('/proc/' + parent + '/task/' + tid + '/children', 4096).catch(() => "");
                for (const raw of children.trim().split(/\s+/)) {
                    const pid = Number(raw);
                    if (!Number.isSafeInteger(pid) || pid <= 0 || seen.has(pid) || seen.size >= 64) continue;
                    seen.add(pid);
                    const info = await processStat(pid).catch(() => null);
                    if (!info || info.ppid !== parent) continue;
                    queue.push(pid);
                    const path = await link('/proc/' + pid + '/exe').catch(() => "");
                    if (ownershipEnabled) {
                        const chain = ancestry.get(parent);
                        if (!chain || chain.length >= 32) continue;
                        ancestry.set(pid, [...chain, { pid, ...info, executable: path }]);
                    }
                    if (path !== executable) continue;
                    const args = await boundedRead('/proc/' + pid + '/cmdline', 16384).catch(() => "");
                    // Chrome may rewrite argv into one space-separated process title.
                    const type = /(?:^|[\0\s])--type=(gpu-process|renderer)(?=[\0\s]|$)/.exec(args)?.[1];
                    if (type && result.length < maxProcesses) result.push({ pid, type, ...info, ...(ownershipEnabled ? { ancestry: ancestry.get(pid) } : {}) });
                }
            }
        }
        return result;
    }
    async function verifyDiagnosticGpu(item) {
        if (ended || item.type !== "gpu-process") return false;
        const fresh = (await ownedProcesses()).filter(row => row.type === "gpu-process");
        if (fresh.length !== 1 || fresh[0].pid !== item.pid || fresh[0].startTicks !== item.startTicks) return false;
        if (!await verifyOwnedIdentity(item)) return false;
        const uid = process.getuid?.();
        if (!Number.isSafeInteger(uid) || uid === 0) return false;
        for (const pid of [browserPid, item.pid]) {
            const text = await boundedRead('/proc/' + pid + '/status', 16384);
            const row = text.split(String.fromCharCode(10)).find(line => line.startsWith("Uid:"));
            const values = row?.slice(4).trim().split(/\s+/).map(Number);
            if (!values || values.length !== 4 || values.some(value => value !== uid)) return false;
        }
        const namespace = await link('/proc/' + item.pid + '/ns/mnt');
        if (namespace !== await link('/proc/self/ns/mnt')) return false;
        if (ended || !await verifyOwnedIdentity(item)) return false;
        item.mountNamespace = namespace;
        item.uid = uid;
        return true;
    }
    const nativeDiagnostic = diagnosticEnabled ? nativeDiagnosticFactory({ environment, launch,
        discover: async () => {
            const candidates = (await ownedProcesses()).filter(item => item.type === "gpu-process");
            if (candidates.length !== 1) return null;
            const item = { ...candidates[0], executable };
            return await verifyDiagnosticGpu(item) ? item : null;
        }, verify: verifyDiagnosticGpu, ...nativeDiagnosticOptions }) : undefined;
    async function stopPerf() {
        if (!perf || perfStopped) return;
        perfStopped = true;
        const signal = value => {
            try { if (Number.isSafeInteger(perf.pid) && perf.pid > 0) signalGroup(perf.pid, value); else perf.kill(value); } catch {}
        };
        signal("SIGINT");
        let timeout;
        await Promise.race([perfDone, new Promise(resolve => { timeout = setTimeout(resolve, stopGraceMs); })]);
        clearTimeout(timeout);
        // Kill the whole owned group even if timeout exited first: perf may remain.
        signal("SIGKILL");
        await Promise.race([perfDone, new Promise(resolve => { const t = setTimeout(resolve, 250); t.unref?.(); })]);
    }
    async function beginPerf(item) {
        if (nativeAttempted || ended || perfStopped) return;
        nativeAttempted = true;
        const binary = environment.LUMYTE_BROWSER_PERF;
        if (!binary) { nativeStatus = "unavailable-no-configured-tool"; return; }
        const current = await processStat(item.pid);
        if (ended || perfStopped) return;
        if (current.startTicks !== item.startTicks) { nativeStatus = "unavailable-pid-reused"; return; }
        let pendingSpool;
        try {
            pendingSpool = await spoolCreate(join(tmpdir(), "lumyte-owned-gpu-perf-"));
            if (ended || perfStopped) return;
            await spoolChmod(pendingSpool, 0o700);
            if (ended || perfStopped) return;
            const launched = launch("timeout", ["--signal=INT", "--kill-after=2s", "300s", binary, "record", "-e", "cpu-clock:u", "-F", "49", "--call-graph", "dwarf,8192", "-m", "256", "--timestamp", "--clockid", "mono", "--no-buildid-cache", "--switch-output=8M", "--switch-max-files=2", "-o", join(pendingSpool, "gpu.perf.data"), "-p", String(item.pid)], { detached: true, stdio: ["ignore", "ignore", "pipe"] });
            spool = pendingSpool; pendingSpool = undefined;
            perf = launched; nativeStatus = "recording";
            perf.stderr?.on("data", data => { if (nativeError.length < 4096) nativeError = (nativeError + data.toString()).slice(0, 4096); });
            perfDone = new Promise(resolve => {
                perf.once("error", () => { nativeStatus = "unavailable-launch-error"; resolve(); });
                perf.once("exit", (code, signal) => {
                    const stoppedByOwner = perfStopped && (signal === "SIGINT" || signal === "SIGKILL" || code === 130);
                    nativeStatus = code === 0 || stoppedByOwner ? "stopped" : "unavailable-permission-or-recording-error";
                    resolve();
                });
            });
        } finally {
            if (pendingSpool) await spoolRemove(pendingSpool, { recursive: true, force: true }).catch(() => {});
        }
    }
    async function sample() {
        if (ended) return;
        try {
            const processes = await ownedProcesses();
            const rows = [];
            for (const item of processes) {
                if (hostEnabled && ended) return;
                const identity = item.pid + ":" + item.startTicks;
                identities.set(identity, { pid: item.pid, startTicks: item.startTicks, type: item.type });
                while (identities.size > 32) identities.delete(identities.keys().next().value);
                const sched = (await boundedRead('/proc/' + item.pid + '/schedstat', 256).catch(() => "")).trim().split(/\s+/);
                const threads = [];
                for (const tid of (await list('/proc/' + item.pid + '/task').catch(() => [])).slice(0, maxThreads)) {
                    const t = await boundedRead('/proc/' + item.pid + '/task/' + tid + '/schedstat', 256).catch(() => "");
                    const s = t.trim().split(/\s+/);
                    if (s.length >= 2) threads.push({ tid: Number(tid), runtimeNs: s[0], runqueueWaitNs: s[1] });
                }
                rows.push({ ...item, runtimeNs: sched[0] || null, runqueueWaitNs: sched[1] || null, threadSamples: threads });
                if (!diagnosticEnabled && item.type === "gpu-process") await beginPerf(item);
            }
            let hostSample;
            if (hostEvidence) {
                const items = [{ pid: browserPid, type: "browser", ...browserSnapshot }, ...processes];
                try { hostSample = await hostEvidence.sample(items.map(item => ({ ...item, executable }))); }
                catch { hostSample = { status: "unknown", value: null, reason: "collector-unavailable" }; }
            }
            if (hostEnabled && ended) return;
            samples.push({ atMs: now(), processes: rows, ...(hostEvidence ? { hostEvidence: hostSample } : {}) });
            if (samples.length > maxSamples) { const old = samples.shift(); hostEvidence?.release(old.hostEvidence); dropped++; }
            if (perf && !perfStopped) {
                const files = (await readdir(spool)).filter(x => /^gpu\.perf\.data(?:[.-][0-9]+)?$/.test(x));
                const sizes = await Promise.all(files.map(x => stat(join(spool, x))));
                if (sizes.reduce((sum, x) => sum + x.size, 0) > 64 * 1024 * 1024) { nativeStatus = "size-watchdog"; await stopPerf(); }
            }
        } catch (error) { unavailable = error.message === "browser-exited-or-pid-reused" ? error.message : "proc-unavailable"; }
    }
    async function start() {
        if (timer || rootIdentity || ended) return;
        if (platform !== "linux" || !Number.isSafeInteger(browserPid) || browserPid <= 0) { unavailable = "unsupported-platform-or-pid"; hostEvidence?.finish(unavailable); return; }
        try { browserSnapshot = await processStat(browserPid); rootIdentity = browserSnapshot.startTicks; executable = await link('/proc/' + browserPid + '/exe'); }
        catch { unavailable = "browser-proc-unavailable"; hostEvidence?.finish(unavailable); return; }
        if (hostEvidence) {
            try { await hostEvidence.start({ pid: browserPid, type: "browser", ...browserSnapshot, executable }); }
            catch { /* Optional diagnostic errors cannot replace the verifier outcome. */ }
        }
        await sample();
        if (ended) return;
        timer = setInterval(() => { if (!pending) pending = sample().finally(() => { pending = undefined; }); }, intervalMs);
        timer.unref?.();
    }
    async function finish({ retain = false, directory } = {}) {
        ended = true; clearInterval(timer); timer = undefined;
        const hostMetadata = hostEvidence?.finish();
        if ((hostEvidence || nativeDiagnostic) && pending) {
            let timeout;
            try {
                await Promise.race([pending, new Promise(resolve => { timeout = setTimeout(() => {
                    if (hostMetadata) hostMetadata.pendingSampler = "unknown-finish-budget"; resolve();
                }, 250); })]);
            } finally { clearTimeout(timeout); }
        } else await pending;
        await stopPerf();
        const diagnosticSummary = nativeDiagnostic ? publicSummary(await nativeDiagnostic.finish()) : undefined;
        const metadata = { version: 1, browserPid, rootIdentity, clockTicks, unavailable, dropped, samples, ...(hostEvidence ? { hostEvidence: hostMetadata } : {}), identities: [...identities.values()],
            nativeStatus: diagnosticEnabled ? "diagnostic-" + diagnosticSummary.status : nativeStatus, nativeError: diagnosticEnabled ? "" : nativeError, nativeBytes: 0,
            ...(diagnosticEnabled ? { nativeDiagnostic: diagnosticSummary } : {}),
            limitations: diagnosticEnabled ? "User-approved CI-only sudo diagnostic, no global policy changes. Raw profile export disabled; window/thread coverage and compile-versus-execution attribution remain UNKNOWN." : "Process CPU ticks and scheduler time are not hardware GPU timestamps. Optional perf has no privilege escalation; denied attachment is unavailable, not a captured profile. Stripped/JIT addresses may not distinguish shader compilation from execution. Native segments rotate; byte watchdog limits recording and export. Truncated native files are incomplete, not successful captures." };
        try {
            if (retain && directory) {
                await mkdir(directory, { recursive: true });
                if (spool && !diagnosticEnabled) {
                    const files = (await readdir(spool)).filter(x => /^gpu\.perf\.data(?:[.-][0-9]+)?$/.test(x)).sort().reverse();
                    metadata.nativeFiles = [];
                    for (const name of files) {
                        const path = join(spool, name); const file = await stat(path);
                        if (!file.size) continue;
                        const remaining = 64 * 1024 * 1024 - nativeBytes;
                        if (remaining <= 0) { metadata.nativeTruncated = true; break; }
                        if (file.size > remaining) { await truncate(path, remaining); metadata.nativeTruncated = true; }
                        await copyFile(path, join(directory, name));
                        nativeBytes += Math.min(file.size, remaining); metadata.nativeFiles.push(name);
                    }
                    metadata.nativeBytes = nativeBytes;
                }
                let serialized = JSON.stringify(metadata);
                if (hostEvidence) {
                    const cap = 8 * 1024 * 1024;
                    let bytes = Buffer.byteLength(serialized);
                    while (bytes > cap - 4096 && metadata.samples.length) {
                        bytes -= Buffer.byteLength(JSON.stringify(metadata.samples.shift())) + 1;
                        metadata.hostEvidence.dropped++; metadata.hostEvidence.truncated = true;
                    }
                    metadata.hostEvidence.retainedByteCap = cap;
                    serialized = JSON.stringify(metadata);
                    if (Buffer.byteLength(serialized) >= cap) {
                        metadata.hostEvidence.host = { status: "unknown", value: null, reason: "retained-byte-cap" };
                        serialized = JSON.stringify(metadata);
                    }
                }
                await writeFile(join(directory, "processes.json"), serialized + String.fromCharCode(10));
            }
        } finally { if (spool) await spoolRemove(spool, { recursive: true, force: true }).catch(() => {}); }
        return metadata;
    }
    return { start, finish, sample, ...(nativeDiagnostic ? { nativeCaptureStart: nativeDiagnostic.nativeCaptureStart, nativeCaptureEnd: nativeDiagnostic.nativeCaptureEnd } : {}) };
}

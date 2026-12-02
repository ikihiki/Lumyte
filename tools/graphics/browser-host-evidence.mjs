import { open } from "node:fs/promises";
import { createHash } from "node:crypto";
import { dirname, join, isAbsolute } from "node:path";
import { collectCgroup, boundedText } from "./browser-cgroup.mjs";

const UNKNOWN = reason => ({ status: "unknown", value: null, reason });
const PUBLIC_PATHS = ["/proc/stat", "/proc/pressure/cpu", "/proc/loadavg"];
const HASH_LIMIT = 1024 * 1024 * 1024;
export async function hashHostFile(path, { signal, maxBytes = HASH_LIMIT } = {}) {
    let file;
    try {
        file = await open(path, "r");
        const before = await file.stat();
        if (!before.isFile() || before.size > maxBytes) return UNKNOWN("file-type-or-byte-cap");
        const hash = createHash("sha256"), buffer = Buffer.alloc(65536);
        let bytes = 0;
        while (true) {
            if (signal?.aborted) return UNKNOWN("diagnostic-budget");
            const part = await file.read(buffer, 0, Math.min(buffer.length, maxBytes + 1 - bytes), null);
            if (!part.bytesRead) break;
            bytes += part.bytesRead;
            if (bytes > maxBytes) return UNKNOWN("file-byte-cap");
            hash.update(buffer.subarray(0, part.bytesRead));
        }
        const after = await file.stat();
        if (bytes !== before.size || before.size !== after.size || before.mtimeMs !== after.mtimeMs || before.ino !== after.ino) return UNKNOWN("file-changed");
        return { status: "known", bytes, sha256: hash.digest("hex") };
    } catch { return UNKNOWN("file-unavailable"); }
    finally { if (file) await file.close().catch(() => {}); }
}

// Public read-only host and already-owned process metadata. No GPU commands.
export function createBrowserHostEvidence({ environment = process.env, read = boundedText, list,
    verify, evict, hash = hashHostFile, startupBudgetMs = 1500, sampleBudgetMs = 200,
    maxBytes = 8 * 1024 * 1024, maxProcesses = 8, maxSamples = 120 } = {}) {
    const enabled = environment.LUMYTE_BROWSER_HOST_EVIDENCE === "1";
    const bounded = (value, limit) => Number.isFinite(value) ? Math.max(1, Math.min(limit, Math.floor(value))) : limit;
    startupBudgetMs = bounded(startupBudgetMs, 1500); sampleBudgetMs = bounded(sampleBudgetMs, 200);
    maxBytes = bounded(maxBytes, 8 * 1024 * 1024); maxProcesses = bounded(maxProcesses, 8); maxSamples = bounded(maxSamples, 120);
    const metadata = { enabled, status: enabled ? "pending" : "disabled", bytes: 0, dropped: 0, truncated: false,
        limits: { maxBytes, maxProcesses, maxSamples, startupBudgetMs, sampleBudgetMs, maxPendingOperations: 1 },
        limitations: "Read-only diagnostic overhead is not behavior-free. CPU ticks/PSI/cgroup counters are not GPU timestamps or shader cost attribution. Visible hierarchy only; hidden constraints and physical CPU capacity unknown. Ownership is checked before/after each collection, not an atomic kernel snapshot." };
    let stopped = false, samples = 0, active, inFlightWork;
    const rawIO = new Set();
    const pendingIO = () => ({ ...UNKNOWN("pending-io"), pendingOperations: rawIO.size, workPending: Boolean(inFlightWork) });
    // A wall timeout is not completion of an uncancelable syscall. Keep its slot
    // until the original operation settles, including nested frequency-list races.
    async function trackIO(operation, signal) {
        if (stopped || signal?.aborted) return UNKNOWN("collector-stopped-or-budget");
        if (rawIO.size) return pendingIO();
        const token = {};
        rawIO.add(token);
        try { return await operation(); }
        finally { rawIO.delete(token); }
    }
    const leases = new WeakMap();
    const release = value => {
        if (!value || !leases.has(value)) return;
        metadata.bytes -= leases.get(value); leases.delete(value); samples--;
    };
    const accept = (value, isSample = false) => {
        const bytes = Buffer.byteLength(JSON.stringify(value));
        while (bytes + metadata.bytes > Math.max(0, maxBytes - 65536) && evict?.()) { /* owner releases oldest sample */ }
        if (bytes + metadata.bytes > Math.max(0, maxBytes - 65536)) { metadata.dropped++; metadata.truncated = true; return UNKNOWN("serialized-byte-cap"); }
        metadata.bytes += bytes;
        if (isSample) { leases.set(value, bytes); samples++; }
        return value;
    };
    async function budget(work, ms) {
        if (!enabled || stopped) return UNKNOWN("disabled-stopped-or-capped");
        if (inFlightWork || rawIO.size) return pendingIO();
        const controller = new AbortController(); active = controller;
        let timer;
        const safeRead = async (path, cap = 16384) => {
            if (controller.signal.aborted || stopped) return UNKNOWN("diagnostic-budget");
            try {
                const result = await trackIO(() => read(path, cap), controller.signal);
                if (controller.signal.aborted || stopped) return UNKNOWN("diagnostic-budget");
                return result;
            } catch { return UNKNOWN("read-unavailable"); }
        };
        const workToken = {};
        inFlightWork = workToken;
        const originalWork = Promise.resolve().then(() => work(safeRead, controller.signal))
            .catch(() => UNKNOWN("collector-unavailable"))
            .finally(() => { if (inFlightWork === workToken) inFlightWork = undefined; });
        try {
            return await Promise.race([
                originalWork,
                new Promise(resolve => { timer = setTimeout(() => { controller.abort(); resolve(UNKNOWN("diagnostic-budget")); }, ms); })
            ]);
        } finally { clearTimeout(timer); controller.abort(); if (active === controller) active = undefined; }
    }
    async function verified(item, signal) {
        try { return await trackIO(() => verify(item), signal) === true; }
        catch { return false; } // An exiting process is UNKNOWN, not a failed whole sample.
    }
    async function owned(item, work, signal) {
        if (signal.aborted || !await verified(item, signal) || signal.aborted) return UNKNOWN("owned-identity-unavailable");
        const value = await work();
        if (signal.aborted || !await verified(item, signal)) return UNKNOWN("owned-identity-changed-or-budget");
        return { status: "known", identity: { pid: item.pid, startTicks: item.startTicks, ppid: item.ppid,
            type: item.type, executable: item.executable, ancestry: item.ancestry, mountNamespace: "same-as-collector-rechecked", scope: "owned-browser-or-discovered-descendant-rechecked" }, value };
    }
    async function start(browser) {
        if (!enabled || stopped || inFlightWork || rawIO.size) return;
        const started = performance.now(), startedUtc = new Date().toISOString();
        const startedMonotonic_ns = process.hrtime.bigint().toString();
        const runner = {};
        for (const key of ["ImageOS", "ImageVersion", "RUNNER_OS", "RUNNER_ARCH", "RUNNER_ENVIRONMENT", "RUNNER_REGION", "GITHUB_RUN_ID", "GITHUB_RUN_ATTEMPT", "GITHUB_JOB", "GITHUB_SHA"]) runner[key] = environment[key]?.slice(0, 256) ?? null;
        const facts = await budget(async read => {
            const cpu = await read("/proc/cpuinfo", 262144), kernel = await read("/proc/sys/kernel/osrelease", 4096);
            const cpuFields = {};
            for (const line of (cpu.value ?? "").split(String.fromCharCode(10))) {
                const at = line.indexOf(":"); if (at < 0) continue;
                const key = line.slice(0, at).trim();
                if (["vendor_id", "model name", "cpu family", "model", "stepping", "flags", "cache size", "cpu cores", "siblings"].includes(key) && !(key in cpuFields)) cpuFields[key] = line.slice(at + 1).trim().slice(0, 4096);
            }
            return { cpu: { status: cpu.status, fields: cpuFields, reason: cpu.reason }, kernel };
        }, Math.min(250, startupBudgetMs));
        const remaining = Math.max(1, startupBudgetMs - (performance.now() - started));
        const browserFiles = await budget(async (read, signal) => owned(browser, async () => {
                if (!isAbsolute(browser.executable) || browser.executable.includes(" (deleted)")) return UNKNOWN("invalid-owned-executable");
                const files = {}, base = dirname(browser.executable);
                let remaining = HASH_LIMIT;
                for (const path of [browser.executable, ...["libvk_swiftshader.so", "vk_swiftshader_icd.json", "libvulkan.so.1"].map(n => join(base, n))]) {
                    if (signal.aborted) break;
                    files[path] = await trackIO(() => hash(path, { signal, maxBytes: remaining }), signal);
                    if (files[path].status === "known") remaining -= files[path].bytes;
                }
                return { files, totalByteCap: HASH_LIMIT, note: "Bundled hashes do not prove these libraries were loaded; actual adapter audit remains separate." };
            }, signal), remaining);
        if (stopped) return;
        metadata.host = accept({ startedUtc, startedMonotonic_ns, finishedUtc: new Date().toISOString(),
            finishedMonotonic_ns: process.hrtime.bigint().toString(), elapsedMs: performance.now() - started,
            budgetMs: startupBudgetMs, facts, ...(facts.status === "unknown" ? {} : facts), node: process.version, runner, browserFiles });
        metadata.status = facts.status === "unknown" || browserFiles.status === "unknown" ? "collecting-partial" : "collecting";
    }
    async function sample(items) {
        if (!enabled) return undefined;
        if (stopped) return UNKNOWN("collector-stopped");
        if (inFlightWork || rawIO.size) return pendingIO();
        while (samples >= maxSamples && evict?.()) { /* keep recent history, not only startup */ }
        if (samples >= maxSamples) { metadata.dropped++; return UNKNOWN("sample-cap"); }
        if (items.length > maxProcesses + 1) metadata.dropped += items.length - maxProcesses - 1;
        const result = await budget(async (read, signal) => {
            const began = performance.now();
            const host = {};
            for (const path of PUBLIC_PATHS) host[path] = await read(path, 65536);
            if (host["/proc/stat"].value) host["/proc/stat"].value = host["/proc/stat"].value.split(String.fromCharCode(10)).filter(l => /^cpu[0-9]* /.test(l)).slice(0, 257).join(String.fromCharCode(10));
            let frequency;
            const processes = [], groups = new Map();
            for (const item of items.slice(0, maxProcesses + 1)) {
                if (signal.aborted) break;
                const result = await owned(item, async () => {
                    const group = await collectCgroup({ read, pid: item.pid });
                    group.resolution.gpuProcessMembership = item.type === "gpu-process" && group.procMetadata.membership.status === "known" ? "owned-gpu-process-membership-observed" : "unknown-or-not-gpu";
                    const status = await read("/proc/" + item.pid + "/status", 16384);
                    const allowedCpu = (status.value ?? "").split(String.fromCharCode(10)).filter(l => /^(Cpus_allowed_list|Mems_allowed_list):/.test(l));
                    return { group, allowedCpu: status.status === "known" ? allowedCpu : UNKNOWN(status.reason) };
                }, signal);
                if (result.status === "known") {
                    // Keep process-specific resolution/membership; share only identical raw hierarchy snapshots.
                    const key = JSON.stringify({ root: result.value.group.root, hierarchy: result.value.group.hierarchy });
                    if (!groups.has(key)) groups.set(key, groups.size);
                    const groupId = groups.get(key), { root, hierarchy, ...identity } = result.value.group;
                    result.value.group = { ...identity, groupId };
                }
                processes.push(result);
            }
            if (performance.now() - began > sampleBudgetMs - 25) frequency = UNKNOWN("optional-frequency-budget");
            else {
                let cancel = false, timeout;
                try {
                    frequency = await Promise.race([(async () => {
                        const values = {};
                        const names = (await trackIO(() => list("/sys/devices/system/cpu"), signal)).filter(n => /^cpu[0-9]+$/.test(n)).slice(0, 256);
                        for (const name of names) {
                            if (cancel || signal.aborted) break;
                            values[name] = await read("/sys/devices/system/cpu/" + name + "/cpufreq/scaling_cur_freq", 128);
                        }
                        return { status: "known", values };
                    })(), new Promise(resolve => { timeout = setTimeout(() => resolve(UNKNOWN("optional-frequency-budget")), 20); })]);
                } catch { frequency = UNKNOWN("frequency-unavailable"); }
                finally { cancel = true; clearTimeout(timeout); }
            }
            return { utc: new Date().toISOString(), monotonic_ns: process.hrtime.bigint().toString(), host, frequency, processes,
                groups: [...groups].map(([key, id]) => ({ id, ...JSON.parse(key) })), missingIsUnknown: true };
        }, sampleBudgetMs);
        return stopped ? UNKNOWN("collector-stopped") : accept(result, true);
    }
    return { start, sample, release, finish(reason) { stopped = true; active?.abort(); if (reason) { metadata.status = "unavailable"; metadata.reason = reason; } return metadata; } };
}

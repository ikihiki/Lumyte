// Diagnostic only: no new GPU work, waits, buffer reads, labels or shader exports.
// Every frame association is UNKNOWN: PNG request context is not a UI frame ID.
export function installBrowserDrawTrace(target = globalThis) {
    const safe = fn => { try { return fn(); } catch {} };
    const own = (o, k) => safe(() => Object.getOwnPropertyDescriptor(o, k)?.value);
    const integer = n => Number.isSafeInteger(n) && n >= 0 ? n : null;
    const seen = new WeakSet(), ids = new WeakMap(), modules = new WeakMap(), pipelines = new WeakMap();
    const commands = new WeakMap();
    let nextId = 0, submission = 0, pending = 0, hashes = 0;
    const id = o => {
        if (!o || (typeof o !== 'object' && typeof o !== 'function')) return null;
        if (!ids.has(o)) ids.set(o, ++nextId);
        return ids.get(o);
    };
    function emit(value) {
        safe(() => {
            const payload = 'Browser Draw trace: ' + JSON.stringify(value);
            if (payload.length <= 16384) target.__lumyteCaptureDiagnosticEvent?.(payload);
        });
    }
    function wrap(o, name, observe, asynchronous = false) {
        return safe(() => {
            const original = o?.[name];
            if (typeof original !== 'function') return false;
            const replacement = function (...args) {
                // Intentionally outside safe(): preserve the original throw identity.
                const result = Reflect.apply(original, this, args);
                if (this !== o) return result; // Borrowed receivers are not this object's metadata.
                safe(() => {
                    // Snapshot primitive metadata only; never retain descriptors in a reaction.
                    const accept = observe(args);
                    if (asynchronous) {
                        result.then(value => { safe(() => accept?.(value)); }, () => {});
                    } else accept?.(result);
                });
                return result;
            };
            o[name] = replacement;
            return o[name] === replacement;
        }) ?? false;
    }
    function first(o) {
        if (!o || seen.has(o)) return false;
        seen.add(o); id(o); return true;
    }
    function stage(d) {
        const m = own(d, 'module');
        // Keep the small hash-state record, never the GPU module.
        return modules.get(m) ?? null;
    }
    function pipelineDefinition(p) {
        if (!p) return null;
        const copy = m => m ? { moduleId: m.moduleId, hash: m.hash, hashStatus: m.hashStatus } : null;
        return { pipelineId: p.pipelineId, vertex: copy(p.vertex), fragment: copy(p.fragment), compute: copy(p.compute) };
    }
    function shader(o, d) {
        const m = { moduleId: id(o), hash: null, hashStatus: 'unsupported' };
        modules.set(o, m);
        const code = own(d, 'code');
        if (typeof code !== 'string') return;
        if (pending >= 8 || hashes >= 256 || code.length > 262144) { m.hashStatus = 'limited'; return; }
        if (!target.crypto?.subtle?.digest || !target.TextEncoder) return;
        const bytes = new target.TextEncoder().encode(code);
        pending++; hashes++; m.hashStatus = 'pending';
        try {
            target.crypto.subtle.digest('SHA-256', bytes).then(value => {
                safe(() => {
                    const data = new Uint8Array(value);
                    if (data.length !== 32) { m.hashStatus = 'unsupported'; return; }
                    m.hash = Array.from(data, b => b.toString(16).padStart(2, '0')).join('');
                    m.hashStatus = 'sha256';
                    emit({ kind: 'hash', ...m });
                });
                pending--;
            }, () => { m.hashStatus = 'unsupported'; pending--; });
        } catch { pending--; m.hashStatus = 'unsupported'; }
    }
    function encoder(o) {
        if (!first(o)) return;
        // methodCounts order: draw, drawIndexed, drawIndirect, drawIndexedIndirect,
        // dispatchWorkgroups, dispatchWorkgroupsIndirect, executeBundles (API calls, not bundle-internal draws).
        const state = { commandBufferId: null, operations: 0, methodCounts: [0, 0, 0, 0, 0, 0, 0], omitted: 0, rows: [], unknown: false };
        for (const method of ['beginRenderPass', 'beginComputePass']) {
            if (!wrap(o, method, () => value => pass(value, state, method === 'beginRenderPass'))) state.unknown = true;
        }
        wrap(o, 'finish', () => value => {
            state.commandBufferId = id(value);
            // Immutable primitive snapshot: no resource/descriptor retention.
            commands.set(value, { ...state, methodCounts: state.methodCounts.slice(), rows: state.rows.slice() });
        });
    }
    function pass(o, state, render) {
        if (!first(o)) return;
        const passId = id(o); let pipeline = null, ended = false;
        if (!wrap(o, 'setPipeline', args => { const p = pipelines.get(args[0]); return () => { pipeline = p ?? null; }; })) state.unknown = true;
        const required = render ? ['draw', 'drawIndexed', 'drawIndirect', 'drawIndexedIndirect', 'executeBundles'] : ['dispatchWorkgroups', 'dispatchWorkgroupsIndirect'];
        for (const method of ['draw', 'drawIndexed', 'drawIndirect', 'drawIndexedIndirect', 'dispatchWorkgroups', 'dispatchWorkgroupsIndirect', 'executeBundles']) {
            const installed = wrap(o, method, args => () => {
                state.operations++;
                state.methodCounts[['draw', 'drawIndexed', 'drawIndirect', 'drawIndexedIndirect', 'dispatchWorkgroups', 'dispatchWorkgroupsIndirect', 'executeBundles'].indexOf(method)]++;
                if (state.rows.length >= 128) { state.omitted++; state.unknown = true; return; }
                const indirect = method.includes('Indirect') || method === 'executeBundles';
                const counts = indirect ? [] : args.slice(0, method === 'drawIndexed' ? 5 : method === 'draw' ? 4 : 3)
                    .map(n => Number.isSafeInteger(n) ? n : null);
                state.rows.push({ order: state.operations, passId, method, counts,
                    unknown: ended || indirect || !pipeline,
                    pipeline });
                if (indirect || !pipeline || ended) state.unknown = true;
                if (method === 'executeBundles') pipeline = null;
            });
            if (!installed && required.includes(method)) state.unknown = true;
        }
        if (!wrap(o, 'end', () => () => { ended = true; })) state.unknown = true;
    }
    function device(o) {
        if (!first(o)) return;
        wrap(o, 'createShaderModule', args => value => shader(value, args[0]));
        for (const method of ['createRenderPipeline', 'createRenderPipelineAsync', 'createComputePipeline', 'createComputePipelineAsync']) {
            wrap(o, method, args => {
                const d = args[0];
                const p = { vertex: stage(own(d, 'vertex')), fragment: stage(own(d, 'fragment')), compute: stage(own(d, 'compute')) };
                return value => { pipelines.set(value, { pipelineId: id(value), ...p }); };
            }, method.endsWith('Async'));
        }
        wrap(o, 'createCommandEncoder', () => encoder);
        safe(() => {
            if (!first(o.queue)) return;
            wrap(o.queue, 'submit', args => () => {
                const at = safe(() => target.performance.now());
                const buffers = args[0], length = Array.isArray(buffers) ? integer(own(buffers, 'length')) : null;
                const submitId = ++submission;
                if (length === null || length > 128) {
                    emit({ kind: 'submit', submitId, atMs: Number.isFinite(at) && at >= 0 ? at : null,
                        frame: 'UNKNOWN', part: 0, parts: 1, unknown: true, commandBuffers: [] }); return;
                }
                // At most 128 operation rows per submit, 16 per event. Repeat pipeline/module
                // definitions so early rolling-history eviction does not orphan late draws.
                const chunks = []; let remaining = 128;
                for (let i = 0; i < length; i++) {
                    const b = own(buffers, String(i)), c = commands.get(b);
                    if (!c) {
                        chunks.push({ commandBufferId: id(b), operations: null, methodCounts: null, omitted: 0, rows: [], unknown: true });
                        continue;
                    }
                    const take = Math.min(remaining, c.rows.length); remaining -= take;
                    const omitted = c.omitted + c.rows.length - take;
                    for (let j = 0; j < Math.max(1, take); j += 16) {
                        chunks.push({ commandBufferId: c.commandBufferId, operations: c.operations, methodCounts: c.methodCounts, omitted,
                            unknown: c.unknown || omitted > 0,
                            rows: c.rows.slice(j, Math.min(j + 16, take)).map(r => ({ ...r, pipeline: pipelineDefinition(r.pipeline) })) });
                    }
                }
                if (!chunks.length) chunks.push(null);
                for (let part = 0; part < chunks.length; part++) {
                    const c = chunks[part];
                    emit({ kind: 'submit', submitId, atMs: Number.isFinite(at) && at >= 0 ? at : null,
                        frame: 'UNKNOWN', part, parts: chunks.length, unknown: c?.unknown ?? false, commandBuffers: c ? [c] : [] });
                }
            });
        });
    }
    safe(() => wrap(target.navigator?.gpu, 'requestAdapter', () => value => {
        if (first(value)) wrap(value, 'requestDevice', () => device, true);
    }, true));
}

// Public boundary: strict recursive allowlist, no arbitrary strings/objects survive.
export function projectBrowserDrawTrace(payload) {
    try {
        if (typeof payload !== 'string' || payload.length > 16384 || !payload.startsWith('Browser Draw trace: ')) return;
        const v = JSON.parse(payload.slice(20));
        const num = (n, nullable = false) => nullable && n === null || Number.isSafeInteger(n) && n >= 0;
        const exact = (o, keys) => o && typeof o === 'object' && !Array.isArray(o)
            && Object.keys(o).length === keys.length && keys.every(k => Object.hasOwn(o, k));
        const module = m => m === null || exact(m, ['moduleId', 'hash', 'hashStatus']) && num(m.moduleId)
            && ['unsupported', 'limited', 'pending', 'sha256'].includes(m.hashStatus)
            && (m.hashStatus === 'sha256' ? typeof m.hash === 'string' && /^[a-f0-9]{64}$/.test(m.hash) : m.hash === null);
        const pipeline = p => p === null || exact(p, ['pipelineId', 'vertex', 'fragment', 'compute']) && num(p.pipelineId)
            && module(p.vertex) && module(p.fragment) && module(p.compute);
        if (v?.kind === 'hash') {
            if (!exact(v, ['kind', 'moduleId', 'hash', 'hashStatus']) || !module({ moduleId: v.moduleId, hash: v.hash, hashStatus: v.hashStatus })) return;
        } else if (v?.kind === 'submit') {
            if (!exact(v, ['kind', 'submitId', 'atMs', 'frame', 'part', 'parts', 'unknown', 'commandBuffers']) || !num(v.submitId)
                || !(v.atMs === null || typeof v.atMs === 'number' && Number.isFinite(v.atMs) && v.atMs >= 0)
                || !num(v.part) || !num(v.parts) || v.parts > 256 || v.part >= v.parts
                || v.frame !== 'UNKNOWN' || typeof v.unknown !== 'boolean' || !Array.isArray(v.commandBuffers) || v.commandBuffers.length > 128) return;
            for (const c of v.commandBuffers) {
                if (!exact(c, ['commandBufferId', 'operations', 'methodCounts', 'omitted', 'rows', 'unknown']) || !num(c.commandBufferId, true)
                    || !(c.methodCounts === null || Array.isArray(c.methodCounts) && c.methodCounts.length === 7 && c.methodCounts.every(n => num(n)))
                    || !num(c.operations, true) || !num(c.omitted) || typeof c.unknown !== 'boolean' || !Array.isArray(c.rows) || c.rows.length > 128) return;
                for (const r of c.rows) {
                    if (!exact(r, ['order', 'passId', 'method', 'counts', 'unknown', 'pipeline']) || !num(r.order) || !num(r.passId)
                        || !['draw', 'drawIndexed', 'drawIndirect', 'drawIndexedIndirect', 'dispatchWorkgroups', 'dispatchWorkgroupsIndirect', 'executeBundles'].includes(r.method)
                        || !Array.isArray(r.counts) || r.counts.length > 5 || !r.counts.every(n => n === null || Number.isSafeInteger(n))
                        || typeof r.unknown !== 'boolean' || !pipeline(r.pipeline)) return;
                }
            }
        } else return;
        return { source: 'draw', ...v };
    } catch { return; }
}

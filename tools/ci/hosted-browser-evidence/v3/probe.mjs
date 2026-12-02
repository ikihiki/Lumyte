// Diagnostic only. No API calls except forwarding calls made by the application.
export function installWebGpuProbe(target = globalThis, options = {}) {
    const maxBytes = options.maxBytes ?? 20 * 1024 * 1024;
    const maxRecords = options.maxRecords ?? 20000;
    const rows = [], codes = [], installed = [], ids = new WeakMap(), codeIds = new Map();
    let nextId = 0, bytes = 0, dropped = 0, droppedCodes = 0, droppedMappings = 0;
    const encoders = new WeakMap(), passes = new WeakMap(), commandBuffers = new WeakMap();
    const maxPassesPerEncoder = 256;
    const bufferStates = new WeakMap();
    const maxRangeBytes = options.maxRangeBytes ?? 1024 * 1024;
    let droppedUploads = 0;
    function snapshotUpload(buffer) {
        const state = bufferStates.get(buffer);
        if (!state) return { bufferId: id(buffer), uploadUnknown: true };
        const ranges = state.ranges; state.ranges = [];
        if ((state.usage & 1) !== 0) return { bufferId: id(buffer), excludedReadback: true };
        if (rows.length >= maxRecords || bytes >= maxBytes) { droppedUploads++; return { bufferId: id(buffer), uploadUnknown: true }; }
        let reservedBytes = 0;
        const version = ++state.version;
        return { bufferId: id(buffer), uploadVersion: version, ranges: ranges.map(r => {
            try {
                if (r.range.byteLength > maxRangeBytes) throw new Error("range-cap");
                const bytesView = new Uint8Array(r.range);
                let binary = "";
                for (let i = 0; i < bytesView.length; i += 8192) binary += String.fromCharCode(...bytesView.subarray(i, i + 8192));
                const base64 = target.btoa(binary);
                if (bytes + reservedBytes + base64.length + 512 > maxBytes) throw new Error("total-cap");
                reservedBytes += base64.length + 128;
                return { offset: r.offset, length: bytesView.length, base64 };
            } catch { droppedUploads++; return { offset: r.offset, unknown: true }; }
        }) };
    }
    const safe = fn => { try { return fn(); } catch { return undefined; } };
    const id = value => {
        if (!value || !['object', 'function'].includes(typeof value)) return null;
        if (!ids.has(value)) ids.set(value, ++nextId);
        return ids.get(value);
    };
    const own = (v, key) => safe(() => Object.getOwnPropertyDescriptor(v, key)?.value);
    const stamp = () => safe(() => target.performance.now()) ?? 0;
    const size = value => new TextEncoder().encode(JSON.stringify(value)).length;
    function emit(row) {
        safe(() => {
            const n = size(row);
            if (rows.length >= maxRecords || bytes + n > maxBytes) { dropped++; return; }
            bytes += n; rows.push(row);
        });
    }
    function code(value) {
        if (typeof value !== 'string') return null;
        if (codeIds.has(value)) return codeIds.get(value);
        const n = size(value) + 64;
        if (bytes + n > maxBytes) { droppedCodes++; return null; }
        const key = codes.length + 1;
        codes.push({ id: key, code: value }); codeIds.set(value, key); bytes += n;
        return key;
    }
    function sequence(value, project) {
        // Never consume a caller's iterable. Inspect only ordinary array data slots.
        if (!Array.isArray(value)) return { uninspectedIterable: true };
        const length = own(value, 'length'), result = [];
        if (!Number.isSafeInteger(length) || length > 256) return { omittedLength: length };
        for (let i = 0; i < length; i++) result.push(project(own(value, String(i))));
        return result;
    }
    function scalarRecord(value) {
        if (!value || typeof value !== 'object') return undefined;
        const out = {};
        for (const [key, descriptor] of Object.entries(Object.getOwnPropertyDescriptors(value)).slice(0, 128)) {
            const v = descriptor.value;
            if (['string', 'number', 'boolean'].includes(typeof v) || v === null) out[key] = v;
        }
        return out;
    }
    function stage(value) {
        if (!value) return null;
        return { moduleId: id(own(value, 'module')), entryPoint: own(value, 'entryPoint'), constants: scalarRecord(own(value, 'constants')) };
    }
    function pipeline(value) {
        const fragment = own(value, 'fragment'), multisample = own(value, 'multisample');
        return { vertex: stage(own(value, 'vertex')), fragment: stage(fragment),
            targets: sequence(own(fragment, 'targets'), t => ({ format: own(t, 'format'), writeMask: own(t, 'writeMask'), blend: { color: scalarRecord(own(own(t, 'blend'), 'color')), alpha: scalarRecord(own(own(t, 'blend'), 'alpha')) } })),
            sampleCount: own(multisample, 'count') ?? 1,
            primitive: scalarRecord(own(value, 'primitive')), depthStencil: scalarRecord(own(value, 'depthStencil')) };
    }
    function wrap(constructor, method, asynchronous, describe, completed, before) {
        safe(() => {
            const prototype = target[constructor]?.prototype, descriptor = Object.getOwnPropertyDescriptor(prototype, method);
            if (typeof descriptor?.value !== 'function') return;
            const original = descriptor.value;
            Object.defineProperty(prototype, method, { ...descriptor, value: function (...args) {
                const start = stamp(), receiverId = id(this), callId = ++nextId;
                const pre = safe(() => before?.(this, args));
                let result;
                try { result = Reflect.apply(original, this, args); }
                catch (error) { emit({ method, callId, receiverId, start, end: stamp(), status: 'throw' }); throw error; }
                const end = stamp();
                const extra = safe(() => describe?.(this, args, result));
                emit({ method, callId, receiverId, start, end, status: 'returned', resultId: id(result), ...pre, ...extra });
                if (asynchronous) safe(() => result.then(value => {
                    const extra = safe(() => completed?.(this, value));
                    emit({ method, callId, receiverId, at: stamp(), status: 'fulfilled', valueId: id(value), ...extra });
                }, () => emit({ method, callId, receiverId, at: stamp(), status: 'rejected' })));
                return result;
            } });
            installed.push(constructor + "." + method);
        });
    }
    wrap('GPUAdapter', 'requestDevice', true, adapter => ({ adapterInfo: safe(() => {
        const info = adapter.info;
        return { architecture: info?.architecture, vendor: info?.vendor, device: info?.device, description: info?.description };
    }) }), (_, device) => ({ deviceId: id(device), queueId: id(device.queue) }));
    wrap('GPUDevice', 'createShaderModule', false, (_, args, result) => ({ moduleId: id(result), codeId: code(own(args[0], 'code')) }));
    for (const method of ['createRenderPipeline', 'createRenderPipelineAsync']) wrap('GPUDevice', method, method.endsWith('Async'), (_, args) => pipeline(args[0]));
    wrap('GPUDevice', 'createBuffer', false, (device, args, buffer) => {
        const state = { size: own(args[0], 'size'), usage: own(args[0], 'usage'), version: 0, ranges: [] };
        bufferStates.set(buffer, state);
        return { bufferId: id(buffer), deviceId: id(device), size: state.size, usage: state.usage, mappedAtCreation: own(args[0], 'mappedAtCreation') };
    });
    wrap('GPUBuffer', 'getMappedRange', false, (buffer, args, range) => {
        const state = bufferStates.get(buffer), offset = args[0] ?? 0;
        if (state && (state.usage & 1) !== 0) { /* Readback pixels excluded; no bytes retained. */ }
        else if (state && state.ranges.length < 32 && Number.isSafeInteger(offset)) state.ranges.push({ range, offset });
        else droppedUploads++;
        return { bufferId: id(buffer), offset, length: range.byteLength };
    });
    wrap('GPUBuffer', 'unmap', false, undefined, undefined, buffer => snapshotUpload(buffer));
    wrap('GPUBuffer', 'destroy', false, buffer => ({ bufferId: id(buffer) }), undefined, buffer => { bufferStates.delete(buffer); });
    wrap('GPUCommandEncoder', 'copyBufferToBuffer', false, (encoder, args) => ({ encoderId: id(encoder),
        sourceId: id(args[0]), sourceOffset: args[1], destinationId: id(args[2]), destinationOffset: args[3], size: args[4] }));
    wrap('GPUCommandEncoder', 'clearBuffer', false, (encoder, args) => ({ encoderId: id(encoder), destinationId: id(args[0]), destinationOffset: args[1] ?? 0, size: args[2], unsupportedWrite: true }));
    wrap('GPUCommandEncoder', 'copyTextureToBuffer', false, (encoder, args) => ({ encoderId: id(encoder), destinationId: id(own(args[1], 'buffer')), unsupportedWrite: true }));
    wrap('GPUCommandEncoder', 'beginComputePass', false, encoder => ({ encoderId: id(encoder), unsupportedCompute: true }));
    wrap('GPUDevice', 'createBindGroup', false, (_, args, group) => ({ bindGroupId: id(group),
        entries: sequence(own(args[0], 'entries'), entry => {
            const resource = own(entry, 'resource'), buffer = own(resource, 'buffer');
            return { binding: own(entry, 'binding'), bufferId: id(buffer), resourceId: id(resource),
                offset: own(resource, 'offset') ?? 0, size: own(resource, 'size') };
        }) }));
    wrap('GPURenderPassEncoder', 'setBindGroup', false, (pass, args) => {
        let offsets;
        if (args[2] === undefined) offsets = [];
        else if (Array.isArray(args[2])) offsets = sequence(args[2], v => typeof v === 'number' ? v : null);
        else if (args[2] instanceof Uint32Array) {
            const length = Reflect.apply(Object.getOwnPropertyDescriptor(Object.getPrototypeOf(Uint32Array.prototype), 'length').get, args[2], []);
            const start = args[3] ?? 0, count = args[4] ?? length - start;
            if (Number.isSafeInteger(start) && Number.isSafeInteger(count) && start >= 0 && count >= 0 && count <= 256 && start + count <= length) {
                offsets = []; for (let i = 0; i < count; i++) offsets.push(args[2][start + i]);
            } else offsets = { unknown: true };
        } else offsets = { uninspectedIterable: true };
        return { ...passes.get(pass), passId: id(pass), bindGroupIndex: args[0], bindGroupId: id(args[1]), dynamicOffsets: offsets };
    });
    wrap('GPUDevice', 'createCommandEncoder', false, (device, _, encoder) => {
        encoders.set(encoder, { deviceId: id(device), encoderId: id(encoder), passIds: [], passCount: 0 });
        return { deviceId: id(device), encoderId: id(encoder) };
    });
    wrap('GPUCommandEncoder', 'beginRenderPass', false, (encoder, args, pass) => {
        const encoderId = id(encoder), passId = id(pass), state = encoders.get(encoder);
        const passOrdinal = state ? ++state.passCount : null;
        if (state) {
            if (state.passIds.length < maxPassesPerEncoder) state.passIds.push(passId);
            else droppedMappings++;
        }
        passes.set(pass, { encoderId, passId, passOrdinal, drawOrdinal: 0, pipelineId: null });
        return { encoderId, passId, passOrdinal,
            colorAttachments: sequence(own(args[0], 'colorAttachments'), attachment => {
                if (!attachment) return null;
                const view = own(attachment, 'view'), resolveTarget = own(attachment, 'resolveTarget');
                return { viewId: id(view), resolveTargetId: id(resolveTarget), format: own(view, 'format'),
                    loadOp: own(attachment, 'loadOp'), storeOp: own(attachment, 'storeOp'), clearValue: scalarRecord(own(attachment, 'clearValue')) };
            }), depthStencilAttachment: safe(() => {
                const a = own(args[0], 'depthStencilAttachment');
                return a ? { viewId: id(own(a, 'view')), ...scalarRecord(a) } : null;
            }) };
    });
    wrap('GPURenderPassEncoder', 'setPipeline', false, (pass, args) => {
        const state = passes.get(pass), pipelineId = id(args[0]);
        if (state) state.pipelineId = pipelineId;
        return { ...state, passId: id(pass), pipelineId };
    });
    for (const method of ['setViewport', 'setScissorRect']) wrap('GPURenderPassEncoder', method, false, (pass, args) => {
        const state = passes.get(pass), values = args.map(v => typeof v === 'number' ? v : null);
        if (state) state[method === 'setViewport' ? 'viewport' : 'scissor'] = values;
        return { ...state, passId: id(pass), values };
    });
    for (const method of ['draw', 'drawIndexed', 'drawIndirect', 'drawIndexedIndirect']) wrap('GPURenderPassEncoder', method, false, (pass, args) => {
        const state = passes.get(pass);
        if (state) state.drawOrdinal++;
        const indirect = method.endsWith('Indirect');
        return { ...state, passId: id(pass), drawArgs: indirect ? undefined : args.map(v => typeof v === 'number' ? v : null),
            indirectBufferId: indirect ? id(args[0]) : undefined, indirectOffset: indirect && typeof args[1] === 'number' ? args[1] : undefined };
    });
    wrap('GPURenderPassEncoder', 'end', false, pass => ({ ...passes.get(pass), passId: id(pass) }));
    wrap('GPUCommandEncoder', 'finish', false, (encoder, _, buffer) => {
        const state = encoders.get(encoder);
        const mapping = { deviceId: state?.deviceId, encoderId: id(encoder), commandBufferId: id(buffer),
            passIds: state?.passIds.slice() ?? [], passCount: state?.passCount ?? 0,
            mappingTruncated: (state?.passCount ?? 0) > maxPassesPerEncoder };
        commandBuffers.set(buffer, mapping);
        return mapping;
    });
    wrap('GPUQueue', 'submit', false, (_, args) => ({ commandBufferIds: sequence(args[0], id),
        commandMappings: sequence(args[0], buffer => commandBuffers.get(buffer) ?? { commandBufferId: id(buffer), missingMapping: true }) }));
    wrap('GPUQueue', 'onSubmittedWorkDone', true);
    target.__lumyteWebGpuProbeSnapshot = () => ({ version: 3, maxBytes, maxRecords, bytes, dropped, droppedCodes, droppedMappings, droppedUploads, maxRangeBytes, maxPassesPerEncoder,
        truncated: dropped > 0 || droppedCodes > 0 || droppedMappings > 0 || droppedUploads > 0, installed, rows, codes,
        limitations: 'CPU wall observations only; promise reactions add overhead; arbitrary iterables are never inspected; no new GPU work/fences; bounded emitted specialized WGSL only.' });
}

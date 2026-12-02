import { installBrowserGpuTrace } from './browser-gpu-trace.mjs';
import test from 'node:test';
import assert from 'node:assert/strict';
import { webcrypto, createHash } from 'node:crypto';
import { runInNewContext } from 'node:vm';
import { readFile } from 'node:fs/promises';
import { installBrowserDrawTrace, projectBrowserDrawTrace } from './browser-draw-trace.mjs';
const prefix = 'Browser Draw trace: ';
const flush = async () => { for (let i = 0; i < 12; i++) await Promise.resolve(); };
async function fixture(options = {}) {
    const calls = [], events = [], promises = {}, error = new Error('PRIVATE_SENTINEL');
    const result = {};
    const record = (self, name, args) => { calls.push({ self, name, args }); if (options.throwMethod === name) throw error; };
    class Pass {
        setPipeline(...a) { record(this, 'setPipeline', a); return result; }
        draw(...a) { record(this, 'draw', a); return result; }
        drawIndexed(...a) { record(this, 'drawIndexed', a); return result; }
        drawIndirect(...a) { record(this, 'drawIndirect', a); return result; }
        drawIndexedIndirect(...a) { record(this, 'drawIndexedIndirect', a); return result; }
        dispatchWorkgroups(...a) { record(this, 'dispatchWorkgroups', a); return result; }
        dispatchWorkgroupsIndirect(...a) { record(this, 'dispatchWorkgroupsIndirect', a); return result; }
        executeBundles(...a) { record(this, 'executeBundles', a); return result; }
        end(...a) { record(this, 'end', a); return result; }
    }
    class Encoder {
        beginRenderPass(...a) { record(this, 'beginRenderPass', a); return new Pass(); }
        beginComputePass(...a) { record(this, 'beginComputePass', a); return new Pass(); }
        finish(...a) { record(this, 'finish', a); return {}; }
    }
    class Queue {
        submit(...a) { record(this, 'submit', a); return result; }
        onSubmittedWorkDone(...a) { record(this, 'onSubmittedWorkDone', a); return Promise.resolve(); }
    }
    class Device {
        queue = new Queue();
        createShaderModule(...a) { record(this, 'createShaderModule', a); return {}; }
        createRenderPipeline(...a) { record(this, 'createRenderPipeline', a); return {}; }
        createComputePipeline(...a) { record(this, 'createComputePipeline', a); return {}; }
        createRenderPipelineAsync(...a) { record(this, 'createRenderPipelineAsync', a); return promises.pipeline = options.reject ? Promise.reject(error) : Promise.resolve({}); }
        createComputePipelineAsync(...a) { record(this, 'createComputePipelineAsync', a); return promises.compute = options.reject ? Promise.reject(error) : Promise.resolve({}); }
        createCommandEncoder(...a) { record(this, 'createCommandEncoder', a); return new Encoder(); }
    }
    if (options.partial) {
        delete Pass.prototype.drawIndexedIndirect;
        delete Device.prototype.createComputePipelineAsync;
        Object.defineProperty(Pass.prototype, 'drawIndirect', { value: Pass.prototype.drawIndirect, writable: false });
    }
    const device = new Device();
    const adapter = { requestDevice(...a) { record(this, 'requestDevice', a); return promises.device = Promise.resolve(device); } };
    const gpu = { requestAdapter(...a) { record(this, 'requestAdapter', a); return promises.adapter = Promise.resolve(adapter); } };
    const target = { navigator: { gpu }, performance: { now: () => 123.5 }, TextEncoder,
        crypto: options.crypto === undefined ? webcrypto : options.crypto,
        __lumyteCaptureDiagnosticEvent: value => { if (options.logThrows) throw error; events.push(value); } };
    // Prove toString initializer has no module-scope dependencies.
    runInNewContext('(' + installBrowserDrawTrace.toString() + ')(target)', { target, TextEncoder, Uint8Array });
    if (options.gpuTrace) installBrowserGpuTrace(target);
    const ap = gpu.requestAdapter(); assert.equal(ap, promises.adapter); assert.equal(await ap, adapter);
    const dp = adapter.requestDevice(); assert.equal(dp, promises.device); assert.equal(await dp, device);
    await flush();
    return { device, calls, events, error, result, promises,
        submit(command) { assert.equal(device.queue.submit([command]), result); },
        rows() { return events.map(projectBrowserDrawTrace).filter(x => x?.kind === 'submit').flatMap(x => x.commandBuffers.flatMap(c => c.rows)); },
        summaries() { return events.map(projectBrowserDrawTrace).filter(x => x?.kind === 'submit'); } };
}
function recordDraw(f, pipeline, count = 1) {
    const e = f.device.createCommandEncoder({ label: 'PRIVATE_SENTINEL' });
    const pass = e.beginRenderPass({ label: 'PRIVATE_SENTINEL' });
    if (pipeline) assert.equal(pass.setPipeline(pipeline), f.result);
    for (let i = 0; i < count; i++) assert.equal(pass.draw(6, 1, 0, 0), f.result);
    assert.equal(pass.end(), f.result);
    return e.finish();
}
test('real request chain, receiver/args/one-call/result identity; hashes and submit join without extra GPU calls', async () => {
    const f = await fixture();
    const code = 'PRIVATE_SENTINEL shader';
    const descriptor = { code, label: 'PRIVATE_SENTINEL' };
    const shader = f.device.createShaderModule(descriptor);
    const p = f.device.createRenderPipeline({ vertex: { module: shader }, fragment: { module: shader } });
    const b = recordDraw(f, p);
    // Wait for the CPU hash only, never a GPU completion in the observer.
    for (let i = 0; i < 20 && !f.events.length; i++) await new Promise(resolve => setImmediate(resolve));
    f.submit(b);
    const row = f.rows()[0]; assert.equal(row.unknown, false); assert.deepEqual(row.counts, [6, 1, 0, 0]);
    assert.equal(row.pipeline.vertex.moduleId, row.pipeline.fragment.moduleId);
    assert.equal(row.pipeline.fragment.hash, createHash('sha256').update(code).digest('hex'));
    assert.equal(f.summaries()[0].frame, 'UNKNOWN');
    assert.equal(f.summaries()[0].commandBuffers[0].commandBufferId > 0, true);
    assert.ok(f.events.every(x => x.length <= 16384 && projectBrowserDrawTrace(x)));
    assert.ok(!f.events.join('').includes('PRIVATE_SENTINEL'));
    assert.equal(f.calls.filter(x => x.name === 'submit').length, 1);
    assert.equal(f.calls.filter(x => x.name === 'onSubmittedWorkDone').length, 0);
    for (const name of ['requestAdapter', 'requestDevice', 'createShaderModule', 'createRenderPipeline', 'createCommandEncoder', 'beginRenderPass', 'draw', 'end', 'finish']) {
        assert.equal(f.calls.filter(x => x.name === name).length, 1, name);
    }
    assert.equal(f.calls.find(x => x.name === 'createShaderModule').self, f.device);
    assert.equal(f.calls.find(x => x.name === 'createShaderModule').args[0], descriptor);
    const borrowed = {};
    assert.equal(f.device.queue.submit.call(borrowed, []), f.result);
    assert.equal(f.calls.at(-1).self, borrowed);
});
test('sync throw identity and observer failures cannot replace original results/errors', async () => {
    const f = await fixture({ throwMethod: 'draw', logThrows: true });
    const e = f.device.createCommandEncoder(), p = e.beginRenderPass();
    assert.throws(() => p.draw(6), error => error === f.error);
    assert.equal(f.calls.filter(c => c.name === 'draw').length, 1);
    f.submit(e.finish()); assert.equal(f.events.length, 0);
});
test('async render/compute pipeline promises and rejection identity are unchanged', async () => {
    for (const reject of [false, true]) {
        const f = await fixture({ reject });
        for (const [name, key] of [['createRenderPipelineAsync', 'pipeline'], ['createComputePipelineAsync', 'compute']]) {
            const promise = f.device[name]({}); assert.equal(promise, f.promises[key]);
            if (reject) await assert.rejects(promise, e => e === f.error);
            else {
                const pipeline = await promise; await flush();
                f.submit(recordDraw(f, pipeline));
                assert.ok(f.rows().at(-1).pipeline.pipelineId > 0);
            }
            assert.equal(f.calls.filter(c => c.name === name).length, 1);
        }
    }
});
test('compute/indexed ordering; indirect/bundles and unknown pipeline never fake direct counts', async () => {
    const f = await fixture({ crypto: null });
    const m = f.device.createShaderModule({ code: 'PRIVATE_SENTINEL' });
    const pipeline = f.device.createComputePipeline({ compute: { module: m } });
    const e = f.device.createCommandEncoder(), p = e.beginComputePass();
    p.setPipeline(pipeline); p.dispatchWorkgroups(2, 3, 1); p.drawIndexed(6, 1, 0, -2, 0);
    p.dispatchWorkgroupsIndirect({}, 0); p.drawIndirect({}, 0); p.drawIndexedIndirect({}, 0);
    p.executeBundles([{}]); p.draw(6); p.end(); f.submit(e.finish());
    const rows = f.rows(); assert.equal(rows.length, 7);
    assert.deepEqual(rows.map(r => r.order), [1, 2, 3, 4, 5, 6, 7]);
    assert.equal(rows[0].pipeline.compute.hashStatus, 'unsupported');
    assert.deepEqual(rows[1].counts, [6, 1, 0, -2, 0]);
    for (const r of rows.slice(2, 6)) { assert.equal(r.unknown, true); assert.deepEqual(r.counts, []); }
    assert.equal(rows[6].pipeline, null); assert.equal(rows[6].unknown, true);
});
test('hash pending/limits/rejection, getter descriptors, unsupported/missing methods are safe', async () => {
    const f = await fixture({ crypto: { subtle: { digest: () => new Promise(() => {}) } } });
    let getterCalls = 0;
    const getter = { get code() { getterCalls++; throw new Error('PRIVATE_SENTINEL'); } };
    const modules = Array.from({ length: 9 }, () => f.device.createShaderModule({ code: 'x' }));
    modules.push(f.device.createShaderModule(getter));
    modules.push(f.device.createShaderModule({ code: 'x'.repeat(262145) }));
    for (const m of modules) f.submit(recordDraw(f, f.device.createRenderPipeline({ fragment: { module: m } })));
    assert.equal(getterCalls, 0);
    assert.deepEqual(f.rows().map(r => r.pipeline.fragment.hashStatus), [...Array(8).fill('pending'), 'limited', 'unsupported', 'limited']);
    assert.ok(f.rows().every(r => r.pipeline.fragment.hash === null));
    const g = await fixture({ crypto: { subtle: { digest: () => Promise.reject(new Error('PRIVATE_SENTINEL')) } } });
    const m = g.device.createShaderModule({ code: 'x' }); await flush();
    g.submit(recordDraw(g, g.device.createRenderPipeline({ fragment: { module: m } })));
    assert.equal(g.rows()[0].pipeline.fragment.hashStatus, 'unsupported');
    assert.doesNotThrow(() => installBrowserDrawTrace({}));
    assert.doesNotThrow(() => installBrowserDrawTrace(Object.freeze({ navigator: {} })));
});
test('per-command and per-submit caps, chunks, omitted rows and unsupported iterable never re-iterate', async () => {
    const f = await fixture({ crypto: null });
    const m = f.device.createShaderModule({ code: 'x' });
    const p = f.device.createRenderPipeline({ fragment: { module: m } });
    const b = recordDraw(f, p, 150); f.submit(b);
    const events = f.summaries(); assert.equal(events.length, 8);
    assert.equal(f.rows().length, 128); assert.ok(events.every(e => e.commandBuffers[0].operations === 150 && e.commandBuffers[0].omitted === 22));
    assert.equal(events[0].parts, 8); assert.ok(events.every(e => e.unknown));
    assert.deepEqual(events[0].commandBuffers[0].methodCounts, [150, 0, 0, 0, 0, 0, 0]);
    assert.ok(f.events.reduce((n, e) => n + e.length, 0) < 256 * 1024);
    let iterations = 0;
    const iterable = { *[Symbol.iterator]() { iterations++; yield b; } };
    f.device.queue.submit(iterable); assert.equal(iterations, 0); // fake original intentionally does not consume it
    assert.equal(f.summaries().at(-1).unknown, true);
    f.device.queue.submit(Array(129).fill(b)); assert.equal(f.summaries().at(-1).unknown, true);
    f.device.queue.submit([b, b]);
    const last = f.summaries().filter(e => e.submitId === 4);
    assert.equal(last.flatMap(e => e.commandBuffers.flatMap(c => c.rows)).length, 128);
    assert.ok(last.at(-1).commandBuffers[0].omitted >= 128);
    assert.equal(f.calls.filter(c => c.name === 'draw').length, 150);
    assert.equal(f.calls.filter(c => c.name === 'submit').length, 4);
});
test('total hash budget is finite even when every earlier digest finishes', async () => {
    let digests = 0;
    const f = await fixture({ crypto: { subtle: { digest: () => { digests++; return Promise.resolve(new Uint8Array(32).buffer); } } } });
    let m;
    for (let i = 0; i < 257; i++) { m = f.device.createShaderModule({ code: 'x' }); await flush(); }
    assert.equal(digests, 256);
    f.submit(recordDraw(f, f.device.createRenderPipeline({ fragment: { module: m } })));
    assert.equal(f.rows()[0].pipeline.fragment.hashStatus, 'limited');
});
test('strict recursive public schema rejects arbitrary/private fields, malformed strings, sizes and enums', async () => {
    const f = await fixture(); f.submit(recordDraw(f));
    const good = JSON.parse(f.events.at(-1).slice(prefix.length));
    const project = value => projectBrowserDrawTrace(prefix + JSON.stringify(value));
    assert.ok(project(good));
    const mutations = [v => { v.secret = 'PRIVATE_SENTINEL'; }, v => { v.frame = 65; }, v => { v.atMs = 'PRIVATE_SENTINEL'; },
        v => { v.commandBuffers[0].rows[0].label = 'PRIVATE_SENTINEL'; },
        v => { v.commandBuffers[0].rows[0].method = 'PRIVATE_SENTINEL'; },
        v => { v.commandBuffers[0].rows[0].counts = [0.5]; },
        v => { v.commandBuffers[0].rows = Array(129).fill(v.commandBuffers[0].rows[0]); },
        v => { v.commandBuffers = Array(129).fill(v.commandBuffers[0]); },
        v => { v.commandBuffers[0].rows[0].pipeline = { pipelineId: 1, vertex: { moduleId: 2, hashStatus: 'sha256', hash: 'PRIVATE_SENTINEL' }, fragment: null, compute: null }; }];
    for (const mutate of mutations) { const v = structuredClone(good); mutate(v); assert.equal(project(v), undefined); }
    for (const value of ['', prefix + '{', prefix + 'null', prefix + '[]', prefix + 'x'.repeat(16385)]) assert.equal(projectBrowserDrawTrace(value), undefined);
});
test('partial/frozen methods and coexisting GPU trace do not add work or change receivers', async () => {
    const f = await fixture({ partial: true, gpuTrace: true });
    const p = f.device.createRenderPipeline({}); const b = recordDraw(f, p); f.submit(b);
    assert.equal(f.calls.filter(c => c.name === 'draw').length, 1);
    assert.equal(f.calls.filter(c => c.name === 'submit').length, 1);
    assert.equal(f.calls.filter(c => c.name === 'onSubmittedWorkDone').length, 0);
    assert.equal(f.rows().length, 1);
    assert.equal(f.summaries()[0].unknown, true); // Missing/frozen hooks make counts a lower bound.
});
test('verifier opts in only with explicit flag and changes no production payload', async () => {
    const source = await readFile(new URL('../../samples/Lumyte.UI.Transitions.Browser.Sample/verify-browser.mjs', import.meta.url), 'utf8');
    assert.ok(source.includes('if (process.env.LUMYTE_BROWSER_DRAW_TRACE === "1")'));
    assert.ok(source.includes('installBrowserDrawTrace.toString()'));
});

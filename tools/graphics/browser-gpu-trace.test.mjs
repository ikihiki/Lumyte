import assert from "node:assert/strict";
import test from "node:test";
import vm from "node:vm";
import { readFile } from "node:fs/promises";
import { installBrowserGpuAudit } from "./browser-gpu.mjs";
import { browserGpuTraceEnabled, installBrowserGpuTrace } from "./browser-gpu-trace.mjs";

function fixture() {
    const logs = [];
    const calls = [];
    const descriptor = {};
    const pipeline = {};
    const error = new Error("original failure");
    let mode = "success";
    const promises = [];
    function method(object, name, value, async = false) {
        object[name] = function (...args) {
            assert.equal(this, object);
            assert.equal(args.length, 1);
            assert.equal(args[0], descriptor);
            calls.push(name);
            if (mode === "throw") throw error;
            if (!async) return value;
            const promise = mode === "reject" ? Promise.reject(error) : Promise.resolve(value);
            promises.push(promise);
            return promise;
        };
    }
    const buffer = {}, queue = {}, device = { queue }, adapter = {}, gpu = {};
    method(gpu, "requestAdapter", adapter, true);
    method(adapter, "requestDevice", device, true);
    method(device, "createBuffer", buffer);
    method(device, "createRenderPipeline", pipeline);
    method(device, "createRenderPipelineAsync", pipeline, true);
    method(queue, "submit", undefined);
    method(queue, "onSubmittedWorkDone", undefined, true);
    method(buffer, "mapAsync", undefined, true);
    let tick = 0;
    const page = { TextEncoder, navigator: { gpu }, performance: { now: () => ++tick },
        __lumyteCaptureDiagnosticEvent: payload => logs.push(JSON.parse(payload.slice("Browser GPU trace: ".length))),
        console: { info: () => { throw new Error("Unexpected normal-path console output"); } } };
    return { page, logs, calls, descriptor, pipeline, error, promises, gpu, adapter, device, queue, buffer,
        mode(value) { mode = value; } };
}

async function connect(f) {
    const adapterPromise = f.gpu.requestAdapter(f.descriptor);
    assert.equal(adapterPromise, f.promises.at(-1));
    assert.equal(await adapterPromise, f.adapter);
    const devicePromise = f.adapter.requestDevice(f.descriptor);
    assert.equal(devicePromise, f.promises.at(-1));
    assert.equal(await devicePromise, f.device);
    assert.equal(f.device.createBuffer(f.descriptor), f.buffer);
}

test("trace opt-in is explicit locally and enabled by the existing hosted software gate", () => {
    assert.equal(browserGpuTraceEnabled({}), false);
    assert.equal(browserGpuTraceEnabled({ LUMYTE_BROWSER_GPU_TRACE: "0" }), false);
    assert.equal(browserGpuTraceEnabled({ LUMYTE_BROWSER_GPU_TRACE: "1" }), true);
    assert.equal(browserGpuTraceEnabled({ LUMYTE_REQUIRE_SOFTWARE_WEBGPU: "1" }), true);
});

test("serialized hook observes real app receivers, arguments, exact return/promise identities; no extra work", async () => {
    const f = fixture();
    vm.runInNewContext(`(${installBrowserGpuTrace.toString()})();`, f.page);
    assert.deepEqual(f.calls, []);
    await connect(f);
    assert.equal(f.device.createRenderPipeline(f.descriptor), f.pipeline);
    assert.equal(f.queue.submit(f.descriptor), undefined);
    for (const [object, name] of [[f.device, "createRenderPipelineAsync"], [f.queue, "onSubmittedWorkDone"], [f.buffer, "mapAsync"]]) {
        const result = object[name](f.descriptor);
        assert.equal(result, f.promises.at(-1));
        await result;
        const events = f.logs.filter(event => event.method === name);
        assert.deepEqual(events.map(event => event.status), ["start", "fulfilled"]);
        assert.ok(events[1].elapsedMs > 0);
        assert.equal(events[0].id, events[1].id);
    }
    assert.deepEqual(f.calls, ["requestAdapter", "requestDevice", "createBuffer", "createRenderPipeline", "submit", "createRenderPipelineAsync", "onSubmittedWorkDone", "mapAsync"]);
    for (const name of ["createRenderPipeline", "submit"]) assert.deepEqual(f.logs.filter(e => e.method === name).map(e => e.status), ["start", "returned"]);
});

test("original synchronous throws and asynchronous rejection objects/promises are preserved", async () => {
    const f = fixture();
    installBrowserGpuTrace(f.page);
    await connect(f);
    f.mode("throw");
    for (const [object, name] of [[f.gpu, "requestAdapter"], [f.adapter, "requestDevice"], [f.device, "createRenderPipeline"], [f.device, "createRenderPipelineAsync"], [f.queue, "submit"], [f.queue, "onSubmittedWorkDone"], [f.buffer, "mapAsync"], [f.device, "createBuffer"]]) {
        assert.throws(() => object[name](f.descriptor), error => error === f.error);
        if (name !== "createBuffer") assert.equal(f.logs.at(-1).status, "throw");
    }
    f.mode("reject");
    for (const [object, name] of [[f.gpu, "requestAdapter"], [f.adapter, "requestDevice"], [f.device, "createRenderPipelineAsync"], [f.queue, "onSubmittedWorkDone"], [f.buffer, "mapAsync"]]) {
        const promise = object[name](f.descriptor);
        assert.equal(promise, f.promises.at(-1));
        await assert.rejects(promise, error => error === f.error);
        assert.equal(f.logs.at(-1).status, "rejected");
    }
});

test("missing GPU, frozen methods, throwing metadata/console do not break app", async () => {
    assert.doesNotThrow(() => installBrowserGpuTrace({}));
    assert.doesNotThrow(() => installBrowserGpuTrace({ get navigator() { throw new Error("metadata"); } }));
    const f = fixture();
    f.page.console.info = () => { throw new Error("logging"); };
    f.page.performance.now = () => { throw new Error("clock"); };
    installBrowserGpuTrace(f.page);
    await connect(f);
    assert.equal(f.device.createRenderPipeline(f.descriptor), f.pipeline);
    const g = fixture();
    Object.freeze(g.gpu);
    installBrowserGpuTrace(g.page);
    assert.equal(await g.gpu.requestAdapter(g.descriptor), g.adapter);
});

test("logging is bounded without suppressing subsequent actual calls", async () => {
    const f = fixture();
    installBrowserGpuTrace(f.page);
    await connect(f);
    for (let i = 0; i < 1100; i++) f.queue.submit(f.descriptor);
    assert.equal(f.logs.length, 2000);
    assert.equal(f.logs.at(-1).truncated, true);
    assert.equal(f.calls.filter(name => name === "submit").length, 1100);
});

test("coexists with the pre-app adapter audit in verifier injection order", async () => {
    const f = fixture();
    vm.runInNewContext(`(${installBrowserGpuTrace.toString()})();(${installBrowserGpuAudit.toString()})();`, f.page);
    await connect(f);
    f.queue.submit(f.descriptor);
    assert.equal(f.page.__lumyteBrowserGpuAudit.requests.length, 1);
    assert.deepEqual(f.logs.filter(e => e.method === "submit").map(e => e.status), ["start", "returned"]);
});

test("Transitions injects conditionally before navigation, retains capture and known-timeout stage", async () => {
    const source = await readFile(new URL("../docs/browser-tests/cases/ui-transitions.mjs", import.meta.url), "utf8");
    assert.match(source, /if \(traceGpu\) \{\s+await command\("Page.addScriptToEvaluateOnNewDocument"/);
    assert.ok(source.indexOf("installBrowserGpuTrace.toString()") < source.indexOf('await command("Page.navigate"'));
    assert.ok(source.includes('Buffer.from(await evaluate(`${probe}.CapturePngAsync()`), "base64")'));
    assert.match(source, /stage === "entry-midpoint-png" && failure instanceof BrowserEvaluationFailure/);
    assert.ok(!source.includes('stage = "connected-'));
});

test("device destruction and loss chronology is bounded and does not replace the loss promise", async () => {
    const f = fixture();
    let lose;
    const original = new Promise(resolve => { lose = resolve; });
    f.device.lost = original;
    let destroys = 0;
    f.device.destroy = function () { assert.equal(this, f.device); destroys++; };
    installBrowserGpuTrace(f.page);
    await connect(f);
    f.device.destroy();
    assert.equal(f.device.lost, original);
    lose({reason:"unknown",message:"x".repeat(4096)});
    await original;
    await Promise.resolve();
    assert.equal(destroys, 1);
    assert.deepEqual(f.logs.filter(e => e.method === "destroy").map(e => e.status), ["start", "returned"]);
    const event = f.logs.find(e => e.method === "device.lost");
    assert.equal(event.reason, "unknown");
    assert.equal(event.message.length, 2048);
    assert.ok(event.atMs > f.logs.find(e => e.method === "destroy").atMs);
});

test("throwing loss metadata cannot reject diagnostic observer reactions", async () => {
    const f = fixture();
    f.device.lost = Promise.resolve({ get reason() { throw new Error("metadata"); } });
    installBrowserGpuTrace(f.page);
    await connect(f);
    await Promise.resolve();
    assert.equal(f.logs.some(e => e.method === "device.lost"), false);
    assert.equal(f.device.createRenderPipeline(f.descriptor), f.pipeline);
});

test("pipeline diagnostics retain byte counts but never shader source or descriptors", async () => {
    const f = fixture();
    const modules = [];
    f.device.createShaderModule = function (descriptor) {
        assert.equal(this, f.device);
        const module = {};
        modules.push({ module, descriptor });
        return module;
    };
    vm.runInNewContext(`(${installBrowserGpuTrace.toString()})();`, f.page);
    await connect(f);
    const vertex = f.device.createShaderModule({ code: "λ" });
    const fragment = f.device.createShaderModule({ code: "private-shader" });
    assert.equal(vertex, modules[0].module);
    assert.equal(fragment, modules[1].module);
    Object.assign(f.descriptor, { vertex: { module: vertex }, fragment: { module: fragment } });
    assert.equal(f.device.createRenderPipeline(f.descriptor), f.pipeline);
    const promise = f.device.createRenderPipelineAsync(f.descriptor);
    assert.equal(promise, f.promises.at(-1));
    await promise;
    for (const row of f.logs.filter(value => value.method.startsWith("createRenderPipeline"))) {
        assert.equal(row.vertexSourceBytes, 2);
        assert.equal(row.fragmentSourceBytes, 14);
    }
    assert.equal(JSON.stringify(f.logs).includes("private-shader"), false);
    assert.equal(JSON.stringify(f.logs).includes("descriptor"), false);
});

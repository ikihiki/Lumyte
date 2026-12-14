import { browserGpuArguments, requiresSoftwareWebGpu, installBrowserGpuAudit, verifySoftwareWebGpu } from "./browser-gpu.mjs";
import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { mkdtemp, readFile, rm } from "node:fs/promises";
import { createServer } from "node:http";
import { tmpdir } from "node:os";
import { extname, resolve, sep } from "node:path";
import { setTimeout as delay } from "node:timers/promises";

const root = resolve(process.argv[2] ?? "artifacts/browser/documentation/wwwroot");
const entryPage = process.argv.includes("--entry-page") ? process.argv[process.argv.indexOf("--entry-page") + 1] : "graphics/browser/index.html";
if (!entryPage || entryPage.startsWith("/") || entryPage.split("/").includes("..")) throw new Error("Invalid entry page");
const executable = process.env.CHROME ?? "chromium";
const profile = await mkdtemp(resolve(tmpdir(), "lumyte-caps-"));
const types = { ".html": "text/html", ".js": "text/javascript", ".json": "application/json", ".wasm": "application/wasm" };
const server = createServer(async (request, response) => {
    try {
        const pathname = decodeURIComponent(new URL(request.url, "http://localhost").pathname);
        const path = resolve(root, `.${pathname === "/" ? "/index.html" : pathname}`);
        if (!path.startsWith(`${root}${sep}`)) {
            response.writeHead(403).end();
            return;
        }
        const contents = await readFile(path);
        response.writeHead(200, { "Content-Type": types[extname(path)] ?? "application/octet-stream" }).end(contents);
    } catch {
        response.writeHead(404).end();
    }
});
await new Promise((resolve, reject) => {
    server.once("error", reject);
    server.listen(0, "127.0.0.1", resolve);
});

let browser;
let socket;
try {
    await readFile(resolve(root, entryPage));
    browser = spawn(executable, [
        "--headless", "--no-sandbox", "--disable-dev-shm-usage",
        ...browserGpuArguments(),
        "--remote-debugging-port=0", `--user-data-dir=${profile}`, "about:blank",
    ], { stdio: ["ignore", "ignore", "pipe"] });
    let diagnostics = "";
    let launchError;
    browser.on("error", error => { launchError = error; });
    browser.stderr.on("data", data => { diagnostics += data; });
    const launchDeadline = Date.now() + 60000;
    let debuggerPort;
    while (!debuggerPort && Date.now() < launchDeadline) {
        if (launchError) { throw launchError; }
        const match = /DevTools listening on ws:\/\/127\.0\.0\.1:(\d+)/.exec(diagnostics);
        debuggerPort = match?.[1];
        if (!debuggerPort) { await delay(100); }
    }
    assert.ok(debuggerPort, `Browser did not start: ${diagnostics}`);
    const pages = await (await fetch(`http://127.0.0.1:${debuggerPort}/json/list`)).json();
    const page = pages.find(value => value.type === "page");
    assert.ok(page, "No browser page");
    socket = new WebSocket(page.webSocketDebuggerUrl);
    await new Promise((resolve, reject) => {
        socket.addEventListener("open", resolve, { once: true });
        socket.addEventListener("error", reject, { once: true });
    });
    let nextId = 0;
    const pending = new Map();
    const errors = [];
    const progress = [];
    socket.addEventListener("message", event => {
        const message = JSON.parse(event.data);
        if (message.id) {
            const action = pending.get(message.id);
            pending.delete(message.id);
            if (!action) { return; }
            if (message.error) { action.reject(new Error(JSON.stringify(message.error))); }
            else { action.resolve(message.result); }
        } else if (message.method === "Runtime.exceptionThrown") {
            errors.push(message.params.exceptionDetails.exception?.description ?? message.params.exceptionDetails.text);
        } else if (message.method === "Runtime.consoleAPICalled") {
            const text = message.params.args.map(value => value.description ?? String(value.value)).join(" ");
            if (message.params.type === "error") { errors.push(text); }
            else { progress.push(text); }
        }
    });
    function command(method, params = {}) {
        const id = ++nextId;
        return new Promise((resolve, reject) => {
            const timeout = setTimeout(() => {
                pending.delete(id);
                reject(new Error(`CDP timeout: ${method}`));
            }, method === "Page.navigate" ? 60000 : 10000);
            pending.set(id, {
                resolve: value => { clearTimeout(timeout); resolve(value); },
                reject: error => { clearTimeout(timeout); reject(error); },
            });
            socket.send(JSON.stringify({ id, method, params }));
        });
    }
    await command("Runtime.enable");
    if (requiresSoftwareWebGpu()) {
        await command("Page.enable");
        await command("Page.addScriptToEvaluateOnNewDocument", { source: `(${installBrowserGpuAudit.toString()})();` });
    }
    await command("Page.navigate", { url: `http://127.0.0.1:${server.address().port}/${entryPage}` });
    const deadline = Date.now() + 180000;
    let result;
    while (Date.now() < deadline) {
        const response = await command("Runtime.evaluate", {
            expression: "JSON.stringify({result:document.querySelector('#caps')?.dataset.result,report:document.querySelector('#caps')?.textContent})",
            returnByValue: true,
        });
        result = JSON.parse(response.result.value ?? "{}");
        if (result.result) { break; }
        await delay(100);
    }
    if (result?.result !== "passed") {
        const version = await (await fetch(`http://127.0.0.1:${debuggerPort}/json/version`)).json();
        console.error("Browser version:", JSON.stringify(version));
        const gpuSocket = new WebSocket(version.webSocketDebuggerUrl);
        try {
            const info = await new Promise((resolve, reject) => {
                const timeout = setTimeout(() => reject(new Error("GPU diagnostics timed out")), 10000);
                gpuSocket.addEventListener("open", () => gpuSocket.send(JSON.stringify({ id: 1, method: "SystemInfo.getInfo" })), { once: true });
                gpuSocket.addEventListener("message", event => {
                    const message = JSON.parse(event.data);
                    if (message.id === 1) { clearTimeout(timeout); resolve(message); }
                });
                gpuSocket.addEventListener("error", error => { clearTimeout(timeout); reject(error); }, { once: true });
            });
            console.error("Browser GPU diagnostics:", JSON.stringify(info));
        } catch (error) {
            console.error("GPU diagnostics unavailable:", error);
        } finally {
            gpuSocket.close();
        }
    }
    assert.equal(result?.result, "passed", `${result?.report ?? "Browser timed out"}\n${progress.slice(-40).join("\n")}\n${errors.join("\n")}\n${diagnostics}`);
    assert.match(result.report, /MaxBufferSize: [1-9]\d* bytes/);
    assert.match(result.report, /MaxTextureDimension2D: [1-9]\d* texels/);
    assert.match(result.report, /StorageBufferOffsetAlignment: [1-9]\d* bytes/);
    assert.match(result.report, /Buffer checks passed:/);
    assert.match(result.report, /Texture checks passed:/);
    assert.match(result.report, /Sampler checks passed:/);
    assert.match(result.report, /Argument table checks passed:/);
    assert.match(result.report, /Shader checks passed:/);
    assert.match(result.report, /Command checks passed:/);
    assert.match(result.report, /Render graph checks passed:/);
    assert.match(result.report, /Pipeline checks passed:/);
    assert.match(result.report, /Advanced command checks passed:/);
    assert.match(result.report, /Surface checks passed:/);
    assert.match(result.report, /Multiple surface checks passed:/);
    assert.match(result.report, /Semaphore checks passed:/);
    assert.match(result.report, /Shader binding checks passed:/);
    assert.match(result.report, /MaxTextureArrayLayers: [1-9]\d* layers/);
    assert.deepEqual(errors, [], "Browser reported runtime or console errors.");
    if (requiresSoftwareWebGpu()) {
        const audit = await command("Runtime.evaluate", { expression: "globalThis.__lumyteBrowserGpuAudit", returnByValue: true });
        verifySoftwareWebGpu(audit.result.value);
    }
    console.log(`Browser .NET/WebGPU verification passed\n${result.report}`);
} finally {
    socket?.close();
    if (browser?.pid && browser.exitCode === null && browser.signalCode === null) {
        const stopped = new Promise(resolve => browser.once("exit", resolve));
        const timeout = setTimeout(() => browser.kill("SIGKILL"), 2000);
        browser.kill("SIGTERM");
        await stopped;
        clearTimeout(timeout);
    }
    await new Promise(resolve => server.close(resolve));
    await rm(profile, { recursive: true, force: true, maxRetries: 3 });
}

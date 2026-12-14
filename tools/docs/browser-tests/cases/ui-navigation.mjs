import { createBrowserFlightRecorder } from "../../../graphics/browser-flight-recorder.mjs";
import { captureDiagnosticBinding, captureDiagnosticsEnabled, installCaptureDiagnosticsRequest, createCaptureTraceReporter } from "../../../graphics/browser-capture-trace.mjs";
import { browserGpuArguments, requiresSoftwareWebGpu, installBrowserGpuAudit, verifySoftwareWebGpu } from "../../../graphics/browser-gpu.mjs";
import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { createServer } from "node:http";
import { tmpdir } from "node:os";
import { extname, resolve, sep } from "node:path";
import { inflateSync } from "node:zlib";
import { setTimeout as delay } from "node:timers/promises";

const root = resolve(process.argv[2] ?? "artifacts/browser/documentation/wwwroot");
const entryPage = process.argv.includes("--entry-page") ? process.argv[process.argv.indexOf("--entry-page") + 1] : "ui/navigation-browser/index.html";
if (!entryPage || entryPage.startsWith("/") || entryPage.split("/").includes("..")) throw new Error("Invalid entry page");
const executable = process.env.CHROME ?? "chromium";
const profile = await mkdtemp(resolve(tmpdir(), "lumyte-navigation-"));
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

const traceCapture = captureDiagnosticsEnabled();
const captureTrace = createCaptureTraceReporter();
const flightRecorder = createBrowserFlightRecorder({ sample: "navigation", mode: "default" });
let browser;
let socket;
let command;
try {
    await readFile(resolve(root, entryPage));
    browser = spawn(executable, [
        "--headless", "--no-sandbox", "--disable-dev-shm-usage",
        ...browserGpuArguments(process.platform, "swiftshader"),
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
        flightRecorder.dispatch(message, { stage: "verification" });
        if (message.id) {
            const action = pending.get(message.id);
            pending.delete(message.id);
            if (!action) { return; }
            if (message.error) { action.reject(new Error(JSON.stringify(message.error))); }
            else { action.resolve(message.result); }
        } else if (message.method === "Runtime.bindingCalled" && message.params.name === captureDiagnosticBinding) {
            captureTrace.observe(message.params.payload, { sample: "navigation" });
            captureTrace.observeGpu(message.params.payload, { sample: "navigation" });
        } else if (message.method === "Log.entryAdded") {
            const entry = message.params.entry;
            if (entry.source !== "network") {
                const captureObserved = traceCapture && captureTrace.observe(entry.text, { sample: "navigation" });
                if (entry.level === "error" || /Destroyed texture|Validation Error|Error while parsing WGSL|[Ii]nvalid (?:command|bind|pipeline)/.test(entry.text)) errors.push(entry.text);
                else if (captureObserved) { /* Already forwarded by the bounded reporter. */ }
                else progress.push(entry.text);
            }
        } else if (message.method === "Runtime.exceptionThrown") {
            errors.push(message.params.exceptionDetails.exception?.description ?? message.params.exceptionDetails.text);
        } else if (message.method === "Runtime.consoleAPICalled") {
            const text = message.params.args.map(value => value.description ?? String(value.value)).join(" ");
            const captureObserved = traceCapture && captureTrace.observe(text, { sample: "navigation" });
            if (message.params.type === "error") { errors.push(text); }
            else if (captureObserved) { /* Forwarded once by the bounded reporter, not retained in progress. */ }
            else { progress.push(text); }
        }
    });
    command = (method, params = {}, timeoutMs) => {
        const id = ++nextId;
        const send = () => new Promise((resolve, reject) => {
            const timeout = setTimeout(() => {
                pending.delete(id);
                reject(new Error(`CDP timeout: ${method}`));
            }, timeoutMs ?? (method === "Page.navigate" ? 60000 : method === "Runtime.evaluate" ? 45000 : 10000));
            pending.set(id, {
                resolve: value => { clearTimeout(timeout); resolve(value); },
                reject: error => { clearTimeout(timeout); reject(error); },
            });
            socket.send(JSON.stringify({ id, method, params }));
        });
        return method === "Runtime.evaluate" && /CapturePngAsync\(/.test(params.expression ?? "")
            ? flightRecorder.request(id, { stage: "verification" }, send) : send();
    };
    await command("Runtime.enable");
    if (traceCapture) await command("Runtime.addBinding", { name: captureDiagnosticBinding });
    await command("Log.enable");
    const throttle = Number(process.env.LUMYTE_BROWSER_CPU_THROTTLE ?? 1);
    assert.ok(Number.isFinite(throttle) && throttle >= 1 && throttle <= 20, "CPU throttle must be between 1 and 20");
    if (throttle > 1) await command("Emulation.setCPUThrottlingRate", { rate: throttle });
    if (requiresSoftwareWebGpu()) {
        await command("Page.enable");
        await command("Page.addScriptToEvaluateOnNewDocument", { source: `(${installBrowserGpuAudit.toString()})();` });
    }
    if (traceCapture) {
        await command("Page.enable");
        await command("Page.addScriptToEvaluateOnNewDocument", { source: `(${installCaptureDiagnosticsRequest.toString()})();` });
    }
    await flightRecorder.arm(command, browser.pid);
    await command("Page.navigate", { url: `http://127.0.0.1:${server.address().port}/${entryPage}` });
    async function evaluate(expression) {
        const response = await command("Runtime.evaluate", { expression, returnByValue: true, awaitPromise: true });
        if (response.exceptionDetails) throw new Error(progress.join("\n") + "\n" + JSON.stringify(response.exceptionDetails));
        return response.result.value;
    }
    const deadline = Date.now() + 120000;
    while (Date.now() < deadline) {
        assert.deepEqual(errors, [], "Browser startup failed");
        assert.equal(await evaluate("globalThis.lumyteApplicationError"), undefined);
        if (await evaluate("globalThis.lumyteApplicationProbe?.IsPresented() === true")) break;
        await delay(100);
    }
    // Allow the first GPU presentation to complete before capturing or pressing the UI.
    await delay(1500);
    assert.deepEqual(errors, [], "Browser rendering failed: " + await evaluate("globalThis.lumyteApplicationProbe.GetState()"));
    console.log("Before capture: " + await evaluate("globalThis.lumyteApplicationProbe.GetState()"));
    const captured = Buffer.from(await evaluate("globalThis.lumyteApplicationProbe.CapturePngAsync()"), "base64");
    assert.equal(captured.subarray(1, 4).toString(), "PNG");
    assert.equal(captured.readUInt32BE(16), await evaluate("document.querySelector('canvas').width"));
    assert.equal(captured.readUInt32BE(20), await evaluate("document.querySelector('canvas').height"));
    const chunks = [];
    for (let offset = 8; offset < captured.length;) {
        const length = captured.readUInt32BE(offset);
        if (captured.subarray(offset + 4, offset + 8).toString() === "IDAT") chunks.push(captured.subarray(offset + 8, offset + 8 + length));
        offset += length + 12;
    }
    const pixels = inflateSync(Buffer.concat(chunks));
    const width = captured.readUInt32BE(16);
    function pixel(x, y) {
        const row = y * (width * 4 + 1);
        assert.equal(pixels[row], 0, "The application PNG encoder uses unfiltered scanlines");
        return [...pixels.subarray(row + 1 + x * 4, row + 5 + x * 4)];
    }
    const gray = pixel(20, 20);
    assert.ok(gray.slice(0, 3).every(value => Math.abs(value - 128) <= 2), `sRGB 0.5 must remain approximately 128: ${gray}`);
    assert.equal(gray[3], 255);
    assert.deepEqual(pixel(300, 300), [255, 255, 255, 255]);
    await writeFile(process.env.LUMYTE_UI_APPLICATION_HOST_SCREENSHOT ?? resolve(tmpdir(), "lumyte-ui-application-host.png"), captured);
    const image = await command("Page.captureScreenshot", { format: "png" });
    await writeFile(process.env.LUMYTE_UI_APPLICATION_SCREENSHOT ?? resolve(tmpdir(), "lumyte-ui-application-browser.png"), Buffer.from(image.data, "base64"));
    const rect = JSON.parse(await evaluate("JSON.stringify(document.querySelector('canvas').getBoundingClientRect().toJSON())"));
    const initialUrl = await evaluate("location.href");
    const initialHistory = await evaluate("history.length");
    const identities = (await evaluate("globalThis.lumyteApplicationProbe.GetIdentities()")).split(";");
    await command("Input.dispatchMouseEvent", { type: "mousePressed", x: rect.x + 20, y: rect.y + 20, button: "left", buttons: 1, clickCount: 1 });
    await command("Input.dispatchMouseEvent", { type: "mouseReleased", x: rect.x + 20, y: rect.y + 20, button: "left", buttons: 0, clickCount: 1 });
    while (Date.now() < deadline && !await evaluate("globalThis.lumyteApplicationProbe.GetRoute() === '/details' && globalThis.lumyteApplicationProbe.IsPresented()")) {
        assert.deepEqual(errors, [], "Navigation preparation or presentation failed");
        await delay(50);
    }
    assert.equal(await evaluate("globalThis.lumyteApplicationProbe.GetRoute()"), "/details");
    assert.equal(await evaluate("location.href"), initialUrl, "In-app navigation does not change the URL");
    assert.equal(await evaluate("history.length"), initialHistory, "In-app navigation does not modify browser history");
    const nextIds = (await evaluate("globalThis.lumyteApplicationProbe.GetIdentities()")).split(";");
    assert.equal(nextIds[0], identities[0], "Window identity survives navigation");
    assert.notEqual(nextIds[1], identities[1], "A new surface is published");
    const nextImage = Buffer.from(await evaluate("globalThis.lumyteApplicationProbe.CapturePngAsync()"), "base64");
    const nextChunks = [];
    for (let offset = 8; offset < nextImage.length;) {
        const length = nextImage.readUInt32BE(offset);
        if (nextImage.subarray(offset + 4, offset + 8).toString() === "IDAT") nextChunks.push(nextImage.subarray(offset + 8, offset + 8 + length));
        offset += length + 12;
    }
    const nextPixels = inflateSync(Buffer.concat(nextChunks));
    const nextWidth = nextImage.readUInt32BE(16);
    const nextOffset = 20 * (nextWidth * 4 + 1) + 1 + 20 * 4;
    const nextColor = [...nextPixels.subarray(nextOffset, nextOffset + 4)];
    assert.ok(nextColor.slice(0, 3).every((value, index) => Math.abs(value - [64, 128, 191][index]) <= 2), `The new page must be presented in sRGB: ${nextColor}`);
    assert.equal(nextColor[3], 255);
    await writeFile(resolve(tmpdir(), "lumyte-ui-navigation-after.png"), nextImage);
    await command("Input.dispatchMouseEvent", { type: "mousePressed", x: rect.x + 20, y: rect.y + 20, button: "left", buttons: 1, clickCount: 1 });
    await command("Input.dispatchMouseEvent", { type: "mouseReleased", x: rect.x + 20, y: rect.y + 20, button: "left", buttons: 0, clickCount: 1 });
    while (Date.now() < deadline && !await evaluate("globalThis.lumyteApplicationFinished")) {
        assert.deepEqual(errors, [], "Browser input or cleanup failed");
        await delay(50);
    }
    assert.equal(await evaluate("globalThis.lumyteApplicationFinished"), true, "UI click must stop the application");
    assert.equal(await evaluate("document.querySelectorAll('canvas').length"), 1, "Borrowed canvas remains in the DOM");
    assert.deepEqual(errors, [], "Browser reported errors");
    if (requiresSoftwareWebGpu()) {
        const audit = await command("Runtime.evaluate", { expression: "globalThis.__lumyteBrowserGpuAudit", returnByValue: true });
        verifySoftwareWebGpu(audit.result.value);
    }
    console.log("UI Navigation Browser WebGPU smoke passed: old/new GPU pixels, stable window, fresh surface, unchanged URL/history and orderly stop.");
} catch (failure) {
    await flightRecorder.finish(true);
    if (traceCapture) await captureTrace.failure(command, { sample: "navigation" });
    throw failure;
} finally {
    await flightRecorder.finish();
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

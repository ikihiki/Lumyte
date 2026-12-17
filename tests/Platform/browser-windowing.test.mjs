import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";

class Canvas {
    constructor() {
        this.attributes = new Map();
        this.style = {};
        this.width = 300;
        this.height = 150;
        this.tabIndex = -1;
        this.isConnected = true;
        this.listeners = new Map();
        this.captureListeners = new Map();
        this.gpu = {};
        this.capturedPointers = new Set();
    }
    setPointerCapture(id) { if (this.failCapture) throw new Error("capture failed"); this.captured = id; this.capturedPointers.add(id); }
    hasPointerCapture(id) { return this.capturedPointers.has(id); }
    releasePointerCapture(id) { if (this.capturedPointers.delete(id)) { if (this.captured === id) this.captured = null; this.dispatch("lostpointercapture", { pointerId: id }); } }
    get clientWidth() { return Number.parseFloat(this.style.width) || 300; }
    get clientHeight() { return Number.parseFloat(this.style.height) || 150; }
    getContext(name) { return name === "webgpu" ? this.gpu : null; }
    getAttribute(name) { return this.attributes.get(name) ?? null; }
    setAttribute(name, value) { this.attributes.set(name, value); }
    removeAttribute(name) { this.attributes.delete(name); }
    addEventListener(name, callback, options) {
        this.listenerOptions ??= new Map();
        this.listenerOptions.set(name, options);
        const listeners = options === true || options?.capture ? this.captureListeners : this.listeners;
        const callbacks = listeners.get(name) ?? new Set();
        callbacks.add(callback);
        listeners.set(name, callbacks);
    }
    removeEventListener(name, callback, options) {
        const listeners = options === true || options?.capture ? this.captureListeners : this.listeners;
        listeners.get(name)?.delete(callback);
    }
    dispatch(name, event = {}) {
        event.type ??= name;
        event.preventDefault ??= () => {};
        let stopped = false;
        event.stopImmediatePropagation = () => { stopped = true; };
        for (const listeners of [this.captureListeners, this.listeners]) {
            for (const callback of listeners.get(name) ?? []) {
                if (stopped) return;
                callback(event);
            }
        }
    }
    getClientRects() { return this.style.display === "none" ? [] : [this.getBoundingClientRect()]; }
    getBoundingClientRect() { return { left: 10, top: 20, width: this.clientWidth, height: this.clientHeight }; }
    focus() { document.activeElement = this; this.dispatch("focus"); }
}

globalThis.HTMLCanvasElement = Canvas;
globalThis.document = new Canvas();
document.activeElement = null;
document.hasFocus = () => true;
document.hidden = false;
globalThis.window = new Canvas();
window.devicePixelRatio = 2;
globalThis.MutationObserver = class { observe() {} disconnect() {} };
globalThis.ResizeObserver = class {
    constructor(callback) { this.callback = callback; }
    observe() {}
    disconnect() { this.disconnected = true; }
};
globalThis.getComputedStyle = () => ({ visibility: "visible" });
const code = await readFile(new URL("../../src/Platform/Lumyte.Platform.Browser/wwwroot/lumyte-windowing.js", import.meta.url), "utf8");
const api = await import(`data:text/javascript;base64,${Buffer.from(code).toString("base64")}`);

test("canvas attachment retains its existing WebGPU context and prevents duplicate ownership", () => {
    const canvas = new Canvas();
    canvas.setAttribute("style", "color: red");
    const handle = api.attach(canvas, "test", 400, 300, false);
    assert.equal(api.context(handle), canvas.gpu);
    assert.deepEqual(api.snapshot(handle).slice(0, 6), [400, 300, 800, 600, 2, 0]);
    assert.throws(() => api.attach(canvas, "duplicate", 1, 1, false));
    api.show(handle, true);
    assert.equal(api.snapshot(handle)[5], 1);
    assert.equal(document.activeElement, canvas);
    assert.equal(api.snapshot(handle)[6], 1);
    assert.deepEqual(JSON.parse(api.drainInput(handle)), [{ type: 4, down: true }]);
    assert.equal(api.activate(handle), true);
    api.resize(handle, 100, 50);
    assert.deepEqual(api.snapshot(handle).slice(0, 4), [100, 50, 200, 100]);
    api.detach(handle);
    api.detach(handle);
    assert.equal(canvas.getAttribute("style"), "color: red");
    assert.equal(canvas.width, 300);
    assert.equal(canvas.height, 150);
    assert.equal([...canvas.listeners.values()].reduce((count, set) => count + set.size, 0), 0);
});

test("nonactivating displays preserve focus and DOM input is drained once in receive order", () => {
    const canvas = new Canvas();
    const originalFocus = document.activeElement;
    const handle = api.attach(canvas, "popup host", 100, 50, true);
    api.show(handle, true);
    assert.equal(api.activate(handle), false);
    assert.equal(document.activeElement, originalFocus);
    canvas.dispatch("keydown", { code: "KeyA", repeat: false });
    canvas.dispatch("pointermove", { pointerType: "mouse", pointerId: 1, buttons: 0, clientX: 30, clientY: 25 });
    canvas.dispatch("wheel", { clientX: 35, clientY: 30, deltaX: 60, deltaY: 120, deltaMode: 0 });
    const events = JSON.parse(api.drainInput(handle));
    assert.deepEqual(events.map(e => e.type), [0, 1, 1, 3]);
    assert.equal(events[0].code, "KeyA");
    assert.equal(events[1].x, 20);
    assert.equal(events[2].x, 25);
    assert.equal(events[2].y, 10);
    assert.equal(events[2].capture, events[3].capture);
    assert.equal(events[3].y, -1);
    assert.deepEqual(JSON.parse(api.drainInput(handle)), []);
    canvas.isConnected = false;
    assert.equal(api.snapshot(handle)[7], 0);
    api.detach(handle);
});

test("browser clipboard capabilities and permission rejection are explicit", async () => {
    Object.defineProperty(globalThis, "navigator", { configurable: true, value: {
        clipboard: { readText: async () => "日本語", writeText: async () => { throw new Error("permission denied"); } }
    } });
    globalThis.isSecureContext = false;
    assert.equal(api.hasClipboard(), false);
    globalThis.isSecureContext = true;
    assert.equal(api.hasClipboard(), true);
    assert.equal(await api.readClipboard(), "日本語");
    await assert.rejects(api.writeClipboard("x"), /permission denied/);
});

test("preserve-focus canvases cannot take focus and outside mouse releases are retained", () => {
    const canvas = new Canvas();
    canvas.tabIndex = 0;
    canvas.setAttribute("tabindex", "0");
    const prior = {};
    document.activeElement = prior;
    const handle = api.attach(canvas, "popup", 100, 50, true);
    api.show(handle, true);
    let prevented = false;
    canvas.dispatch("pointerdown", { pointerType: "mouse", pointerId: 1, buttons: 1, clientX: 15, clientY: 25, preventDefault: () => { prevented = true; } });
    canvas.dispatch("pointerup", { pointerType: "mouse", pointerId: 1, buttons: 0, clientX: -10, clientY: -20 });
    assert.equal(prevented, true);
    assert.equal(canvas.tabIndex, -1);
    assert.equal(document.activeElement, prior);
    assert.deepEqual(JSON.parse(api.drainInput(handle)).filter(event => event.type === 2).map(event => event.down), [true, false]);
    document.hasFocus = () => false;
    document.activeElement = canvas;
    assert.equal(api.snapshot(handle)[6], 0);
    document.hasFocus = () => true;
    api.detach(handle);
    assert.equal(canvas.getAttribute("tabindex"), "0");
});

test("mouse capture uses event-time outside positions and ends before normal lost-capture notification", () => {
    const canvas = new Canvas();
    const handle = api.attach(canvas, "capture", 100, 50, true);
    const send = (type, buttons, x, y) => canvas.dispatch(type, { pointerType: "mouse", pointerId: 7, buttons, clientX: x, clientY: y, preventDefault() {} });
    send("pointerdown", 1, 15, 25);
    assert.equal(canvas.hasPointerCapture(7), true);
    send("pointerup", 0, -20, -30);
    const events = JSON.parse(api.drainInput(handle));
    assert.deepEqual(events.map(e => e.type), [1, 2, 1, 2]);
    assert.equal(events[0].capture, events[1].capture);
    assert.equal(events[2].capture, events[3].capture);
    assert.equal(events[2].x, -30);
    assert.equal(events[2].y, -50);
    assert.equal(events[3].down, false);
    assert.equal(canvas.hasPointerCapture(7), false);
    api.detach(handle);
});

test("capture loss cancels every held button once and suppresses the series until neutral", () => {
    const canvas = new Canvas();
    const handle = api.attach(canvas, "loss", 100, 50, true);
    const send = (type, buttons) => canvas.dispatch(type, { pointerType: "mouse", pointerId: 1, buttons, clientX: 15, clientY: 25, preventDefault() {} });
    send("pointerdown", 1);
    send("pointermove", 3);
    api.drainInput(handle);
    canvas.releasePointerCapture(1);
    canvas.dispatch("lostpointercapture", { pointerId: 1 });
    send("pointerup", 2);
    send("pointerup", 0);
    assert.deepEqual(JSON.parse(api.drainInput(handle)).map(e => [e.type, e.x]), [[5, 0], [5, 2]]);
    send("pointerdown", 1);
    assert.equal(JSON.parse(api.drainInput(handle)).filter(e => e.type === 2 && e.down).length, 1);
    api.detach(handle);
});

test("failed capture never publishes Down and hidden pages cancel without a normal Up", () => {
    const canvas = new Canvas();
    const handle = api.attach(canvas, "failure", 100, 50, true);
    canvas.failCapture = true;
    const event = { pointerType: "mouse", pointerId: 1, buttons: 1, clientX: 15, clientY: 25, preventDefault() {} };
    canvas.dispatch("pointerdown", event);
    assert.deepEqual(JSON.parse(api.drainInput(handle)), []);
    canvas.dispatch("pointerup", { ...event, buttons: 0 });
    canvas.failCapture = false;
    canvas.dispatch("pointerdown", event);
    api.drainInput(handle);
    document.hidden = true;
    document.dispatch("visibilitychange");
    document.hidden = false;
    assert.deepEqual(JSON.parse(api.drainInput(handle)).map(e => e.type), [5]);
    api.detach(handle);
});

test("DOM acquisition overflow is bounded and reported without normalizing lost input into Up", () => {
    const canvas = new Canvas();
    const handle = api.attach(canvas, "bounded", 100, 50, true);
    for (let i = 0; i < 16400; i++) canvas.dispatch("keydown", { code: "KeyA", repeat: true });
    const events = JSON.parse(api.drainInput(handle));
    assert.equal(events.length, 16385); // bounded prefix plus one fault marker
    assert.equal(events.at(-1).type, 6);
    assert.deepEqual(JSON.parse(api.drainInput(handle)), [{ type: 6 }]);
    api.setInputEnabled(handle, false);
    assert.deepEqual(JSON.parse(api.drainInput(handle)), []);
    api.detach(handle);
});


test("wheel defaults are opt-in, canvas-scoped and released with input ownership", () => {
    for (const ownWheelDefaults of [true, false]) {
        const canvas = new Canvas();
        const handle = api.attach(canvas, "wheel ownership", 100, 50, true, ownWheelDefaults);
        api.show(handle, true);
        const wheel = (ctrlKey = false) => {
            let prevented = false;
            canvas.dispatch("wheel", { clientX: 30, clientY: 35, deltaX: 0, deltaY: -120, deltaMode: 0, ctrlKey,
                preventDefault() { prevented = true; } });
            return prevented;
        };
        for (const ctrl of [false, true]) {
            assert.equal(wheel(ctrl), ownWheelDefaults, "only opted-in canvas owns defaults");
            assert.deepEqual(JSON.parse(api.drainInput(handle)).map(e => e.type), [1, 3]);
        }
        assert.equal(window.listeners.get("wheel")?.size ?? 0, 0, "no blanket window wheel handler");
        assert.deepEqual(canvas.listenerOptions.get("wheel"), { passive: false });
        api.setInputEnabled(handle, false);
        assert.equal(wheel(true), false);
        assert.deepEqual(JSON.parse(api.drainInput(handle)), []);
        api.setInputEnabled(handle, true);
        api.drainInput(handle);
        assert.equal(wheel(), ownWheelDefaults);
        api.drainInput(handle);
        api.show(handle, false);
        assert.equal(wheel(true), false, "hidden canvas does not own defaults");
        api.drainInput(handle);
        api.show(handle, true);
        canvas.isConnected = false;
        assert.equal(wheel(true), false);
        assert.deepEqual(JSON.parse(api.drainInput(handle)), []);
        canvas.isConnected = true;
        document.hidden = true;
        assert.equal(wheel(true), false, "hidden page does not own defaults");
        assert.deepEqual(JSON.parse(api.drainInput(handle)), []);
        document.hidden = false;
        api.detach(handle);
        assert.equal(wheel(true), false);
        assert.deepEqual(JSON.parse(api.drainInput(handle)), []);
    }
});

function touchEvent(canvas, type, pointerId, x = 30, y = 40) {
    canvas.dispatch(type, { type, pointerType: "touch", pointerId, clientX: x, clientY: y, pressure: 0.6, preventDefault() {} });
}

test("touch drag preserves contact, pressure, logical positions and terminal coordinates", () => {
    const canvas = new Canvas();
    const handle = api.attach(canvas, "touch", 100, 50, false);
    assert.equal(canvas.style.touchAction, "none");
    canvas.getBoundingClientRect = () => ({ left: 10, top: 20, width: 200, height: 100 });
    touchEvent(canvas, "pointerdown", 7);
    touchEvent(canvas, "pointermove", 7, 50, 60);
    touchEvent(canvas, "pointerup", 7, 250, 140);
    const events = JSON.parse(api.drainInput(handle)).filter(e => e.type === 7);
    assert.deepEqual(events.map(e => e.phase), [0, 1, 2]);
    assert.equal(new Set(events.map(e => e.contact)).size, 1);
    assert.deepEqual(events.map(e => [e.x, e.y]), [[10, 10], [20, 20], [120, 60]]);
    assert.equal(events[0].pressure, 0.6);
    assert.equal(events[2].pressure, 0);
    assert.ok(events[0].capture < events[1].capture && events[1].capture < events[2].capture);
    assert.equal(canvas.hasPointerCapture(7), false);
    touchEvent(canvas, "pointerdown", 7);
    const next = JSON.parse(api.drainInput(handle)).find(e => e.type === 7);
    assert.notEqual(next.contact, events[0].contact);
    api.detach(handle);
});

test("multiple touches remain independent and capture loss cancels only its contact", () => {
    const canvas = new Canvas();
    const handle = api.attach(canvas, "touch", 100, 50, true);
    touchEvent(canvas, "pointerdown", 1);
    touchEvent(canvas, "pointerdown", 2);
    assert.equal(canvas.hasPointerCapture(1), true);
    assert.equal(canvas.hasPointerCapture(2), true);
    canvas.releasePointerCapture(1);
    touchEvent(canvas, "pointermove", 1);
    touchEvent(canvas, "pointermove", 2);
    touchEvent(canvas, "pointerup", 2);
    const events = JSON.parse(api.drainInput(handle)).filter(e => e.type === 7);
    assert.deepEqual(events.map(e => e.phase), [0, 0, 3, 1, 2]);
    assert.notEqual(events[0].contact, events[1].contact);
    assert.equal(events[2].contact, events[0].contact);
    assert.equal(events[3].contact, events[1].contact);
    api.detach(handle);
});

test("touch cancellation covers browser cancel, blur, hiding and removal", () => {
    for (const cancel of [
        (c, h) => touchEvent(c, "pointercancel", 1),
        (c, h) => c.dispatch("blur", { relatedTarget: null }),
        (c, h) => api.show(h, false),
        (c, h) => { document.hidden = true; document.dispatch("visibilitychange"); },
        (c, h) => { c.isConnected = false; document.dispatch("visibilitychange"); },
    ]) {
        const canvas = new Canvas();
        const handle = api.attach(canvas, "touch", 100, 50, false);
        touchEvent(canvas, "pointerdown", 1);
        cancel(canvas, handle);
        const events = JSON.parse(api.drainInput(handle)).filter(e => e.type === 7);
        assert.deepEqual(events.map(e => e.phase), [0, 3]);
        assert.equal(canvas.hasPointerCapture(1), false);
        document.hidden = false;
        api.detach(handle);
    }
});

test("failed touch capture and orphan motion cannot start a logical contact", () => {
    const canvas = new Canvas();
    const handle = api.attach(canvas, "touch", 100, 50, true);
    canvas.failCapture = true;
    touchEvent(canvas, "pointerdown", 1);
    touchEvent(canvas, "pointermove", 1);
    touchEvent(canvas, "pointerup", 1);
    assert.deepEqual(JSON.parse(api.drainInput(handle)), []);
    api.detach(handle);
});

test("disabling acquisition clears contacts and stale moves cannot revive them", () => {
    const canvas = new Canvas();
    const handle = api.attach(canvas, "touch", 100, 50, true);
    touchEvent(canvas, "pointerdown", 1);
    api.setInputEnabled(handle, false);
    assert.equal(canvas.hasPointerCapture(1), false);
    assert.deepEqual(JSON.parse(api.drainInput(handle)), []);
    api.setInputEnabled(handle, true);
    api.drainInput(handle);
    touchEvent(canvas, "pointermove", 1);
    touchEvent(canvas, "pointerup", 1);
    assert.deepEqual(JSON.parse(api.drainInput(handle)), []);
    touchEvent(canvas, "pointerdown", 1);
    assert.equal(JSON.parse(api.drainInput(handle)).filter(e => e.type === 7).length, 1);
    api.detach(handle);
});

test("detach releases every touch capture and clears the retired input queue", () => {
    const canvas = new Canvas();
    const handle = api.attach(canvas, "touch", 100, 50, true);
    touchEvent(canvas, "pointerdown", 1);
    touchEvent(canvas, "pointerdown", 2);
    api.detach(handle);
    assert.equal(canvas.hasPointerCapture(1), false);
    assert.equal(canvas.hasPointerCapture(2), false);
    assert.deepEqual(JSON.parse(api.drainInput(handle)), []);
});


test("rejected touch Down retires capture and suppresses the physical series until a new Down", () => {
    for (const busy of [false, true]) {
        const canvas = new Canvas();
        const handle = api.attach(canvas, "bridge", 100, 50, true);
        touchEvent(canvas, "pointerdown", 2);
        const accepted = JSON.parse(api.drainInput(handle)).find(e => e.type === 7);
        api.setTextFocusBridge(handle, () => false);
        handle.textBridgeBusy = busy;
        touchEvent(canvas, "pointerdown", 1);
        assert.equal(canvas.hasPointerCapture(1), false);
        assert.equal(canvas.hasPointerCapture(2), true);
        assert.deepEqual(JSON.parse(api.drainInput(handle)), []);
        handle.textBridgeBusy = false;
        api.setTextFocusBridge(handle, () => true);
        touchEvent(canvas, "pointermove", 1);
        touchEvent(canvas, "pointerup", 1);
        assert.deepEqual(JSON.parse(api.drainInput(handle)), []);
        touchEvent(canvas, "pointermove", 2);
        touchEvent(canvas, "pointerup", 2);
        const retained = JSON.parse(api.drainInput(handle)).filter(e => e.type === 7);
        assert.deepEqual(retained.map(e => e.phase), [1, 2]);
        assert.ok(retained.every(e => e.contact === accepted.contact));
        touchEvent(canvas, "pointerdown", 1);
        touchEvent(canvas, "pointerup", 1);
        const fresh = JSON.parse(api.drainInput(handle)).filter(e => e.type === 7);
        assert.deepEqual(fresh.map(e => e.phase), [0, 2]);
        assert.notEqual(fresh[0].contact, accepted.contact);
        api.detach(handle);
        assert.equal([...canvas.captureListeners.values()].reduce((sum, entries) => sum + entries.size, 0), 0);
    }
});

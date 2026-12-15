import assert from "node:assert/strict";
import test from "node:test";
import { isGraphicsFailure } from "./browser-diagnostics.mjs";

test("normal Browser smoke treats device-loss warnings as failures regardless of console level", () => {
    for (const text of [
        "A valid external Instance reference no longer exists.",
        "Validation Error: texture is not valid",
        "Destroyed texture",
        "Error while parsing WGSL",
        "invalid command",
        "Invalid pipeline",
    ]) assert.equal(isGraphicsFailure(text), true, text);
});
test("normal progress and adapter audit do not become graphics failures", () => {
    for (const text of [
        "Browser WebGPU adapter: SwiftShader",
        "Resources MVT adoption passed",
        "Maps Browser stopped cleanly",
        "",
    ]) assert.equal(isGraphicsFailure(text), false, text);
});

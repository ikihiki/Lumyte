import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";

test("samples use the unified documentation runner and stable documentation IDs", async () => {
    const source = await readFile(new URL("../../build/Build.Samples.cs", import.meta.url), "utf8");
    assert.match(source, /DocumentationRunnerProject/);
    assert.match(source, /features\/.*\.md#/);
    assert.doesNotMatch(source, /samples\/Lumyte\.UI\.[^"]+\.Sample/);
});

test("headless graph and resource projects do not reference native GPU backends", async () => {
    for (const project of ["Lumyte.Graphics.RenderGraph.Tests", "Lumyte.Resources.Graphics.Tests"]) {
        const source = await readFile(new URL(`../../tests/Graphics/${project}/${project}.csproj`, import.meta.url), "utf8");
        assert.doesNotMatch(source, /Lumyte.Graphics.(Vulkan|Wgpu|Direct3D12|Browser)/);
    }
});

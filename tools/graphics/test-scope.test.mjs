import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";

const validation = await readFile(new URL("../../build/Build.Validation.cs", import.meta.url), "utf8");
const ci = await readFile(new URL("../../build/Build.Ci.cs", import.meta.url), "utf8");

test("regular browser CI does not depend on broad sample regressions", () => {
    const lane = ci.split("private Target CiBrowser")[1].split("private Target CiDistribution")[0];
    assert.match(lane, /TestBrowserContracts, TestWasm, TestBrowserAudio/);
    assert.doesNotMatch(lane, /TestBrowserSamples/);
    const wasm = validation.split("private Target TestWasm")[1].split("private Target TestBrowserSamples")[0];
    assert.match(wasm, /Lumyte.Graphics.Browser.Sample/);
    assert.doesNotMatch(wasm, /Lumyte.UI.|Lumyte.Graphics.Text.Parley/);
});

test("broad browser regressions remain available explicitly", () => {
    const samples = validation.split("private Target TestBrowserSamples")[1].split("private Target TestBrowserContracts")[0];
    for (const name of ["Graphics.Text.Parley", "UI.Application", "UI.Navigation", "UI.Pages", "UI.Transitions"]) {
        assert.ok(samples.includes(`Lumyte.${name}.Browser.Sample`), name);
    }
    assert.match(samples, /--sequential/);
    assert.match(samples, /--same-content/);
});

test("API suite leaves RenderGraph policy to CPU recording tests", async () => {
    const source = await readFile(new URL("../../samples/Lumyte.Graphics.Shared/GraphicsExercises.cs", import.meta.url), "utf8");
    const names = source.split("public static IReadOnlyList<string> Names")[1].split(";")[0];
    assert.doesNotMatch(names, /render-graph/);
    assert.match(source, /"render-graph" => await RenderGraphExercise.RunAsync/);
});

test("headless graph and resource projects do not reference native GPU backends", async () => {
    for (const project of ["Lumyte.Graphics.RenderGraph.Tests", "Lumyte.Resources.Graphics.Tests"]) {
        const source = await readFile(new URL(`../../tests/Graphics/${project}/${project}.csproj`, import.meta.url), "utf8");
        assert.doesNotMatch(source, /Lumyte.Graphics.(Vulkan|Wgpu|Direct3D12|Browser)/);
    }
});

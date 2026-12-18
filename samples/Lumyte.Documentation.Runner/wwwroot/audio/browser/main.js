globalThis.lumyteDocumentationKey = new URLSearchParams(location.search).get("example") ?? "features/audio/browser.md#workflow";
import { dotnet } from "../../_framework/dotnet.js";
const button = document.getElementById("start");
const result = document.getElementById("result");
const controls = document.querySelector("fieldset");
const state = document.getElementById("state");
const gain = document.getElementById("gain");
const loop = document.getElementById("loop");
const labels = { Playing: "再生中", Paused: "一時停止中", Stopped: "停止", Completed: "再生終了" };
try {
    const runtime = await dotnet.create();
    await runtime.runMain();
    const exports = await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName);
    const program = exports.Lumyte.Audio.Browser.Sample.Program;
    let timer;
    async function control(action) {
        clearTimeout(timer);
        controls.disabled = button.disabled = true;
        try {
            const value = await program.ControlAsync(action, Number(gain.value) / 100, loop.checked);
            state.textContent = labels[value] ?? value;
            if (value === "Playing" && !loop.checked) timer = setTimeout(() => control("status"), 100);
        } catch (error) {
            state.textContent = String(error);
        } finally {
            controls.disabled = button.disabled = false;
        }
    }
    for (const id of ["play", "pause", "stop"]) document.getElementById(id).onclick = () => control(id);
    gain.oninput = () => { document.getElementById("volume").textContent = gain.value + "%"; };
    gain.onchange = loop.onchange = () => control("settings");
    state.textContent = "停止";
    controls.disabled = button.disabled = false;
    button.onclick = async () => {
        clearTimeout(timer);
        controls.disabled = button.disabled = true;
        state.textContent = "停止";
        try {
            await program.RunAsync();
            result.textContent = program.GetReport();
            result.dataset.result = "passed";
        } catch (error) {
            result.textContent = String(error);
            result.dataset.result = "failed";
        } finally {
            controls.disabled = button.disabled = false;
        }
    };
} catch (error) {
    result.textContent = String(error);
    result.dataset.result = "failed";
}

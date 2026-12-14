globalThis.lumyteDocumentationKey = new URLSearchParams(location.search).get("example") ?? "features/graphics/browser.md#workflow";
import { dotnet } from "../../_framework/dotnet.js";

const output = document.getElementById("caps");
try {
    // Test bootstrap supplies a canvas context; graphics code never obtains a DOM/window handle.
    globalThis.lumyteSurfaceContext = new OffscreenCanvas(8, 6).getContext("webgpu");
    globalThis.lumyteSecondSurfaceContext = new OffscreenCanvas(5, 9).getContext("webgpu");
    globalThis.lumyteInvalidSurfaceContext = {};
    const runtime = await dotnet.create();
    const exitCode = await runtime.runMain();
    if (exitCode !== 0) {
        throw new Error(`.NET exited with code ${exitCode}`);
    }
    const exports = await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName);
    output.textContent = exports.Lumyte.Graphics.Browser.Sample.Program.GetReport();
    output.dataset.result = "passed";
} catch (error) {
    output.textContent = String(error);
    output.dataset.result = "failed";
    console.error(error);
}

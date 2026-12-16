globalThis.lumyteDocumentationKey = new URLSearchParams(location.search).get("example") ?? "features/ui/transitions-browser.md#workflow";
import { dotnet } from "../../_framework/dotnet.js";
globalThis.lumyteApplicationFinished = false;
const phase = document.querySelector('#phase');
const step = document.querySelector('#step');
const next = document.querySelector('#next');
let busy = false;
function fail(error) {
    globalThis.lumyteApplicationError = String(error);
    phase.textContent = String(error);
    step.disabled = next.disabled = true;
    console.error(error);
}
async function run(action) {
    if (busy) return;
    busy = true;
    step.disabled = next.disabled = true;
    try {
        await action();
    } catch (error) {
        fail(error);
    } finally {
        busy = false;
    }
}
function update() {
    if (globalThis.lumyteApplicationFinished || globalThis.lumyteApplicationError) return;
    const probe = globalThis.lumyteApplicationProbe;
    if (!busy && probe.IsPresented()) {
        const route = probe.GetRoute();
        const state = probe.GetState().split(';')[1];
        const idle = state === 'Idle';
        next.disabled = route !== '/' || !idle;
        step.disabled = state !== 'Animating' && !(idle && route === '/');
        const label = (route === '/' ? 'ホーム' : '詳細') + '：' +
            (idle ? (route === '/' ? '「詳細へ」で移動できます。' : '切り替え完了。再読み込みでやり直せます。')
                : state === 'Animating' ? '「0.5秒進める」で演出を進めます。' : '準備中…');
        if (phase.textContent !== label) phase.textContent = label;
    }
    requestAnimationFrame(update);
}
try {
    const runtime = await dotnet.create();
    const exports = await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName);
    globalThis.lumyteApplicationProbe = exports.Lumyte.UI.Transitions.Browser.Sample.BrowserProbe;
    if (globalThis.__lumyteCaptureDiagnosticsRequested === true) globalThis.lumyteApplicationProbe.EnableCaptureDiagnostics(payload => globalThis.__lumyteCaptureDiagnosticEvent(payload));
    step.onclick = () => run(() => globalThis.lumyteApplicationProbe.AdvanceAsync(0.5));
    next.onclick = () => run(() => globalThis.lumyteApplicationProbe.NavigateAsync());
    requestAnimationFrame(update);
    await runtime.runMain(runtime.getConfig().mainAssemblyName, [...new URLSearchParams(location.search).keys()].filter(key => key === "sequential" || key === "same-content").map(key => `--${key}`));
    globalThis.lumyteApplicationFinished = true;
    step.disabled = next.disabled = true;
    phase.textContent = '終了しました。';
} catch (error) {
    fail(error);
}

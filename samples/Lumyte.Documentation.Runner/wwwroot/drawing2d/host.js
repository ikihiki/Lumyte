import { dotnet } from '../_framework/dotnet.js';

globalThis.lumyteDocumentationGraphicsModule = new URL('../lumyte-graphics.js', import.meta.url).href;

const canvas = document.querySelector('canvas');
const status = document.querySelector('#status');
const parameters = new URLSearchParams(location.search);
const key = parameters.get('example');
const theme = parameters.get('theme');
if (theme === 'light' || theme === 'dark') document.documentElement.dataset.theme = theme;
let exports, stopped = false, failed = false, queue = Promise.resolve();

function fail(error) {
    failed = true;
    status.dataset.result = 'failed';
    status.textContent = String(error);
    console.error(error);
}
function dimensions() {
    const bounds = canvas.getBoundingClientRect();
    const width = Math.max(1, Math.min(4096, Math.round(bounds.width * devicePixelRatio)));
    return { width, height: Math.max(1, Math.round(width * 180 / 320)) };
}
const ready = (async () => {
    if (!navigator.gpu) throw new Error('このブラウザーではWebGPUを利用できません。WebGPU対応ブラウザーとHTTPSが必要です。');
    globalThis.lumyteDocumentationKey = key;
    globalThis.lumyteDocumentationContext = canvas.getContext('webgpu');
    if (!globalThis.lumyteDocumentationContext) throw new Error('GPUCanvasContextを取得できません。');
    const runtime = await dotnet.create();
    exports = (await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName)).Lumyte.Documentation.Drawing2D.Browser.Program;
    const exitCode = await runtime.runMain();
    if (exitCode !== 0) throw new Error(`.NET initialization failed: ${exitCode}`);
})();

function input(action, x = 0, y = 0) {
    queue = queue.then(async () => {
        await ready;
        if (stopped || failed) return;
        const { width, height } = dimensions();
        const state = JSON.parse(await exports.InputAsync(action, x, y, width, height));
        await new Promise(resolve => requestAnimationFrame(resolve));
        globalThis.documentationState = state;
        status.dataset.result = 'ready';
        status.dataset.frames = String(state.Frames);
        status.textContent = `C# / WebGPU · (${state.X}, ${state.Y}) · revision ${state.Revision} · frame ${state.Frames}`;
    }).catch(fail);
    return queue;
}
async function stop() {
    await ready.catch(() => {});
    await queue;
    if (!stopped) {
        resizeObserver.disconnect();
        window.removeEventListener('resize', resize);
        resolution.removeEventListener('change', resolutionChanged);
        exports?.Stop();
        stopped = true;
        status.dataset.result = 'stopped';
        status.textContent = '停止しました。GPU完了後に例と描画資源を解放しました。';
    }
}
let point, scheduled = false;
function position(event) {
    const bounds = canvas.getBoundingClientRect();
    return [(event.clientX - bounds.left) * 320 / bounds.width, (event.clientY - bounds.top) * 180 / bounds.height];
}
canvas.addEventListener('pointermove', event => {
    point = position(event);
    if (!scheduled) {
        scheduled = true;
        requestAnimationFrame(() => { scheduled = false; input('move', ...point); });
    }
});
canvas.addEventListener('click', event => {
    // A tap may not be preceded by a pointermove, or its frame may still be queued.
    if (event.detail) input('move', ...position(event));
    input('click');
});
canvas.addEventListener('keydown', event => {
    if (event.key === 'Enter' || event.key === ' ') { event.preventDefault(); input('click'); }
});
const resizeObserver = new ResizeObserver(() => input('frame'));
resizeObserver.observe(canvas);
function resize() { input('frame'); }
window.addEventListener('resize', resize);
let resolution = matchMedia(`(resolution: ${devicePixelRatio}dppx)`);
function resolutionChanged() {
    resolution.removeEventListener('change', resolutionChanged);
    resolution = matchMedia(`(resolution: ${devicePixelRatio}dppx)`);
    resolution.addEventListener('change', resolutionChanged);
    input('frame');
}
resolution.addEventListener('change', resolutionChanged);
window.addEventListener('message', event => {
    if (event.source !== parent || event.origin !== location.origin) return;
    if (event.data?.type === 'lumyte-docs-theme' && ['light', 'dark'].includes(event.data.theme)) {
        document.documentElement.dataset.theme = event.data.theme;
        return;
    }
    if (event.data?.type !== 'lumyte-docs-stop') return;
    stop().then(() => parent.postMessage({ type: 'lumyte-docs-stopped', request: event.data.request }, location.origin)).catch(fail);
});
window.addEventListener('pagehide', () => { stop().catch(() => {}); });
globalThis.documentationReady = input('frame');

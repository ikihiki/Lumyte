import { loadRuntime } from '../preview-runtime.js';

const canvas = document.querySelector('canvas');
const status = document.querySelector('#status');
const parameters = new URLSearchParams(location.search);
const key = parameters.get('example');
if (parameters.get('swatch') === '1' && key?.startsWith('features/ui/components/')) {
    document.documentElement.classList.add('swatch');
    globalThis.activateSwatch = async (x, y) => {
        await input('move', x, y);
        await input('click');
    };
}
const theme = parameters.get('theme');
if (theme === 'light' || theme === 'dark') document.documentElement.dataset.theme = theme;
let session, stopped = false, failed = false, queue = Promise.resolve();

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
    const context = canvas.getContext('webgpu');
    if (!context) throw new Error('GPUCanvasContextを取得できません。');
    session = await (await loadRuntime()).drawing(key, context);
})();

function input(action, x = 0, y = 0) {
    queue = queue.then(async () => {
        await ready;
        if (stopped || failed) return;
        const { width, height } = dimensions();
        if (action === 'frame' && lastWidth === width) return;
        lastWidth = width;
        const state = JSON.parse(await session.input(action, x, y, width, height));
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
        stopped = true;
        await session?.stop();
        status.dataset.result = 'stopped';
        status.textContent = '停止しました。GPU完了後に例と描画資源を解放しました。';
    }
}
globalThis.resetDocumentationExample = () => input('reset');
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
// The first ResizeObserver notification normally repeats the initial frame.
let lastWidth;
const resizeObserver = new ResizeObserver(resize);
resizeObserver.observe(canvas);
function resize() {
    if (dimensions().width !== lastWidth) input('frame');
}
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
window.addEventListener('pagehide', event => { if (!event.persisted) stop().catch(() => {}); });
globalThis.documentationReady = input('frame');

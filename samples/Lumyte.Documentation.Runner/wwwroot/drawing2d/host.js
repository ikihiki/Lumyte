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

// Only timed lessons request animation frames. A slow GPU cannot enqueue
// updates faster than it can present them; other previews remain event-driven.
const keys = new Set();
let tick, previous;
function schedule() {
    const state = globalThis.documentationState;
    if (failed || stopped || !state?.Timed || document.hidden || (!state.Playing && !keys.size)) {
        previous = undefined;
        return;
    }
    if (tick !== undefined) return;
    tick = requestAnimationFrame(async now => {
        if (!document.hidden && (keys.size || globalThis.documentationState.Playing)) {
            const dx = Number(keys.has('ArrowRight')) - Number(keys.has('ArrowLeft'));
            const dy = Number(keys.has('ArrowDown')) - Number(keys.has('ArrowUp'));
            const seconds = previous === undefined ? 0 : (now - previous) / 1000;
            previous = now;
            await input('advance', (dy + 1) * 3 + dx + 1, seconds);
        }
        tick = undefined;
        schedule();
    });
}
function release() {
    keys.clear();
    previous = undefined;
}
canvas.addEventListener('blur', release);
canvas.addEventListener('keyup', event => keys.delete(event.key));
window.addEventListener('blur', release);
document.addEventListener('visibilitychange', () => {
    release();
    schedule();
});

// Both the standalone and embedded hosts load this module. Only seekable
// examples get a transport; C# remains the source of the current time.
let transport;
function createTransport(optionLabel) {
    const controls = document.createElement('div');
    controls.className = 'timeline';
    controls.setAttribute('role', 'group');
    controls.setAttribute('aria-label', 'アニメーションの操作');
    const toggle = document.createElement('button');
    toggle.onclick = () => input('click');
    const rewind = document.createElement('button');
    rewind.textContent = '先頭';
    rewind.onclick = () => input('seek', 0);
    const seek = document.createElement('input');
    seek.type = 'range';
    seek.min = '0';
    seek.step = '0.01';
    seek.setAttribute('aria-label', '時刻（秒）');
    let requested, seeking = false;
    seek.oninput = async () => {
        requested = seek.valueAsNumber;
        if (seeking) return;
        seeking = true;
        while (requested !== undefined) {
            const time = requested;
            requested = undefined;
            await input('seek', time);
        }
        seeking = false;
    };
    const rate = document.createElement('select');
    rate.setAttribute('aria-label', '再生速度');
    for (const speed of ['0.5', '1', '2']) rate.add(new Option(speed + ' 倍', speed));
    rate.value = '1';
    rate.onchange = () => input('speed', Number(rate.value));
    const label = document.createElement('span');
    controls.append(rewind, toggle, seek, label, rate);
    canvas.after(controls);
    let option;
    if (optionLabel) {
        const compare = document.createElement('label');
        compare.className = 'motion-option';
        option = document.createElement('input');
        option.type = 'checkbox';
        option.onchange = () => input('option', Number(option.checked));
        compare.append(option, optionLabel);
        controls.after(compare);
    }
    status.setAttribute('aria-live', 'off');
    return (state, action) => {
        if (action === 'reset') {
            rate.value = '1';
            if (option) option.checked = false;
        }
        toggle.textContent = state.Playing ? '一時停止' : state.Position >= state.Duration ? 'もう一度' : '再生';
        seek.max = String(state.Duration);
        if (requested === undefined) seek.value = String(state.Position);
        const seconds = state.Position.toFixed(2) + ' 秒';
        label.textContent = seconds;
        seek.setAttribute('aria-valuetext', seconds + ' / ' + state.Duration + ' 秒');
    };
}

function input(action, x = 0, y = 0) {
    queue = queue.then(async () => {
        await ready;
        if (stopped || failed) return;
        const { width, height } = dimensions();
        if (action === 'frame' && lastWidth === width) return;
        lastWidth = width;
        const state = JSON.parse(await session.input(action, x, y, width, height));
        globalThis.documentationState = state;
        if (state.Duration > 0) {
            transport ??= createTransport(state.OptionLabel);
            transport(state, action);
        }
        status.dataset.result = 'ready';
        status.dataset.frames = String(state.Frames);
        const label = state.Caption ?? `C# / WebGPU · (${state.X}, ${state.Y}) · revision ${state.Revision} · frame ${state.Frames}`;
        if (status.textContent !== label) status.textContent = label;
        schedule();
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
        release();
        cancelAnimationFrame(tick);
        await session?.stop();
        status.dataset.result = 'stopped';
        status.textContent = '停止しました。GPU完了後に例と描画資源を解放しました。';
    }
}
globalThis.resetDocumentationExample = () => { release(); return input('reset'); };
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
    if (event.detail) {
        const [x, y] = position(event);
        input('move', x, y);
        if (globalThis.documentationState?.Timed) input('tap', x, y);
        else input('click');
        return;
    }
    input('click');
});
canvas.addEventListener('keydown', event => {
    if (globalThis.documentationState?.Timed && !transport && event.key.startsWith('Arrow')) {
        event.preventDefault();
        keys.add(event.key);
        schedule();
    } else if (event.key === 'Enter' || event.key === ' ') {
        event.preventDefault();
        if (!event.repeat) input('click');
    }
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

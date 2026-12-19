import { bindPreviewInput } from './input.js';
import { createStopGate, shouldAdvance } from './stop-gate.js';
// One controller per example, whether its DOM belongs to a standalone
// document, a desktop iframe or an inline preview in the guide.
export function mount(root, host, parameters, loadRuntime) {
    const lifetime = new AbortController();
    const { signal } = lifetime;
    const container = root.host ?? root.documentElement;
    const canvas = root.querySelector('canvas');
    const status = root.querySelector('#status');
    const key = parameters.get('example');
    const responsive = root === document && !window.frameElement && key === 'features/ui/charts/observatory.md#shop-observatory';
    if (responsive) container.classList.add('responsive-dashboard');
    const motion = key?.startsWith('features/animation/');
    const surface = motion ? document.createElement('div') : canvas;
    if (motion) {
        // Keep input, sizing and playback controls stable when switching presenters.
        surface.className = 'motion-surface';
        canvas.replaceWith(surface);
        surface.append(canvas);
    }
    if (parameters.get('swatch') === '1' && key?.startsWith('features/ui/components/')) {
        container.classList.add('swatch');
        host.activateSwatch = async (x, y) => {
            await input('move', x, y);
            await input('click');
        };
    }
    const theme = parameters.get('theme');
    if (theme === 'light' || theme === 'dark') container.dataset.theme = theme;
    let session, stopped = false, failed = false, queue = Promise.resolve();

    function fail(error) {
        failed = true;
        status.dataset.result = 'failed';
        status.textContent = String(error);
        console.error(error);
    }
    function dimensions() {
        const bounds = surface.getBoundingClientRect();
        // Inline previews use the same density cap as Playground.
        const scale = root.host ? Math.min(2, devicePixelRatio) : devicePixelRatio;
        const width = Math.max(1, Math.min(4096, Math.round(bounds.width * scale)));
        return { width, height: responsive ? Math.max(1, Math.min(4096, Math.round(bounds.height * scale))) : Math.max(1, Math.round(width * 180 / 320)) };
    }
    let present;
    async function start() {
        host.lumyteDocumentationKey = key;
        if (!motion && !navigator.gpu) throw new Error('このブラウザーではWebGPUを利用できません。WebGPU対応ブラウザーとHTTPSが必要です。');
        // Keep .NET startup outside the GPU fallback: a failed runtime must not
        // be booted a second time by one tap.
        const runtime = await loadRuntime();
        // Touch devices (including iPad in desktop mode) should not have to
        // initialize the full GPU renderer just to animate circles and rectangles.
        if (!motion || (navigator.gpu && !navigator.maxTouchPoints)) {
            try {
                const context = canvas.getContext('webgpu');
                if (!context) throw new Error('GPUCanvasContextを取得できません。');
                session = await runtime.drawing(key, context);
                return;
            } catch (error) {
                // An exposed navigator.gpu does not guarantee an adapter or device.
                if (!motion) throw error;
            }
        }
        const { createMotionView } = await import('./motion.js');
        session = await runtime.drawing(key, null);
        present = createMotionView(canvas);
    }

    // Only timed lessons request animation frames. A slow GPU cannot enqueue
    // updates faster than it can present them; other previews remain event-driven.
    const keys = new Set();
    let tick, previous;
    function schedule() {
        const state = host.documentationState;
        if (failed || stopped || !state?.Timed || document.hidden || !shouldAdvance(state, keys.size)) {
            previous = undefined;
            return;
        }
        if (tick !== undefined) return;
        tick = requestAnimationFrame(async now => {
            if (!document.hidden && shouldAdvance(host.documentationState, keys.size)) {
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
    surface.addEventListener('blur', release, true);
    surface.addEventListener('keyup', event => keys.delete(event.key));
    window.addEventListener('blur', release, { signal });
    document.addEventListener('visibilitychange', () => {
        release();
        schedule();
    }, { signal });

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
        seek.defaultValue = '0';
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
        surface.after(controls);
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
            if (stopped || failed) return;
            if (action === 'advance' && !shouldAdvance(host.documentationState, keys.size)) return;
            if (!session) await start();
            const { width, height } = dimensions();
            if (action === 'frame' && lastWidth === width && lastHeight === height) return;
            let resized;
            if (responsive && (lastWidth !== width || lastHeight !== height)) {
                const bounds = surface.getBoundingClientRect();
                resized = await session.interact(JSON.stringify({kind:'viewport',width:Math.min(4096,bounds.width),height:Math.min(4096,bounds.height)}),width,height);
            }
            lastWidth = width;
            lastHeight = height;
            const state = JSON.parse(action === 'frame' && resized ? resized : await (action === 'raw'
                ? session.interact(JSON.stringify(x), width, height)
                : session.input(action, x, y, width, height)));
            rawValues.navigation = state.CaptureNavigation ? 'true' : null;
            rawValues['navigation.panAxes'] = rawValues['navigation.zoomAxes'] = 'Both';
            raw.update({_acceptsInput: state.AcceptsInput ? 'true' : 'false'});
            if (!state.AcceptsInput) { surface.tabIndex = 0; surface.style.touchAction = legacyTouchAction; }
            if (present) present(state.Shapes);
            host.documentationState = state;
            if (state.Duration > 0) {
                transport ??= createTransport(state.OptionLabel);
                transport(state, action);
            }
            status.dataset.result = 'ready';
            status.dataset.frames = String(state.Frames);
            const label = state.Caption ?? `C# / WebGPU · (${state.X}, ${state.Y}) · revision ${state.Revision} · frame ${state.Frames}`;
            const caption = present ? 'C# / SVG · ' + label : label;
            if (status.textContent !== caption) status.textContent = caption;
            schedule();
        }).catch(fail);
        return queue;
    }
    const legacyTouchAction = surface.style.touchAction;
    const rawValues = {};
    const raw = bindPreviewInput(surface, rawValues, value => input('raw', value), () => {});
    const stop = createStopGate({
        pending: () => queue,
        seal: () => {
            stopped = true;
            raw.dispose();
            lifetime.abort();
            resizeObserver.disconnect();
            window.removeEventListener('resize', resize);
            resolution.removeEventListener('change', resolutionChanged);
            release();
            cancelAnimationFrame(tick);
        },
        dispose: async () => {
            await session?.stop();
            status.dataset.result = 'stopped';
            status.textContent = '停止しました。描画資源を解放しました。';
        },
    });
    host.stopDocumentationExample = stop;
    host.resetDocumentationExample = () => { release(); return input('reset'); };
    let point, scheduled = false;
    function position(event) {
        const bounds = surface.getBoundingClientRect();
        return [(event.clientX - bounds.left) * 320 / bounds.width, (event.clientY - bounds.top) * 180 / bounds.height];
    }
    surface.addEventListener('pointermove', event => {
        if (host.documentationState?.AcceptsInput) return;
        point = position(event);
        if (!scheduled) {
            scheduled = true;
            requestAnimationFrame(() => { scheduled = false; input('move', ...point); });
        }
    });
    surface.addEventListener('click', event => {
        if (host.documentationState?.AcceptsInput) return;
        // A tap may not be preceded by a pointermove, or its frame may still be queued.
        if (event.detail) {
            const [x, y] = position(event);
            input('move', x, y);
            if (host.documentationState?.Timed) input('tap', x, y);
            else input('click');
            return;
        }
        input('click');
    });
    surface.addEventListener('keydown', event => {
        if (host.documentationState?.AcceptsInput) return;
        if (host.documentationState?.Timed && !transport && event.key.startsWith('Arrow')) {
            event.preventDefault();
            keys.add(event.key);
            schedule();
        } else if (event.key === 'Enter' || event.key === ' ') {
            event.preventDefault();
            if (!event.repeat) input('click');
        }
    });
    // The first ResizeObserver notification normally repeats the initial frame.
    let lastWidth, lastHeight;
    const resizeObserver = new ResizeObserver(resize);
    resizeObserver.observe(surface);
    function resize() {
        const size = dimensions();
        if (size.width !== lastWidth || size.height !== lastHeight) input('frame');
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
    if (root === document) window.addEventListener('message', event => {
        if (event.source !== parent || event.origin !== location.origin) return;
        if (event.data?.type === 'lumyte-docs-theme' && ['light', 'dark'].includes(event.data.theme)) {
            container.dataset.theme = event.data.theme;
            return;
        }
        if (event.data?.type !== 'lumyte-docs-stop') return;
        stop().then(() => parent.postMessage({ type: 'lumyte-docs-stopped', request: event.data.request }, location.origin)).catch(fail);
    }, { signal });
    window.addEventListener('pagehide', event => { if (!event.persisted) stop().catch(() => {}); }, { signal });
    // Establish the standalone viewport before the first expensive GPU frame.
    // Appending transport after drawing otherwise immediately resizes the canvas.
    if (responsive) transport = createTransport('Focus 3 min / full range');
    host.documentationReady = input('frame');
}

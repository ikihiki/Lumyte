// Import in this realm, not in each iframe. The runtime resolves its own
// assets relative to the published interactive application.
globalThis.lumytePreviewRuntime = () => import('/interactive/preview-runtime.js').then(host => host.loadRuntime());

function element(tag, className, text) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text) node.textContent = text;
    return node;
}

function warmOnApproach() {
    const connection = navigator.connection;
    if (navigator.maxTouchPoints > 0 || connection?.saveData || ['slow-2g', '2g', '3g'].includes(connection?.effectiveType)
        || !('IntersectionObserver' in window)) return;
    const observer = new IntersectionObserver(entries => {
        if (!entries.some(entry => entry.isIntersecting)) return;
        observer.disconnect();
        function warm() {
            if (document.visibilityState !== 'visible') return;
            // Speculation must not hide errors on explicit launch or create a GPU device.
            globalThis.lumytePreviewRuntime().catch(() => {});
        }
        if ('requestIdleCallback' in window) requestIdleCallback(warm, { timeout: 1500 });
        else setTimeout(warm, 0);
    }, { rootMargin: '200px' });
    for (const section of document.querySelectorAll('.example')) {
        if (section.dataset.exampleKind === 'signals' || navigator.gpu) observer.observe(section);
    }
}

async function showPosters() {
    const cards = document.querySelectorAll('.example[data-example-kind="drawing2d"]');
    if (!cards.length) return;
    const response = await fetch('./previews.json');
    if (!response.ok) return;
    const posters = await response.json();
    for (const section of cards) {
        const run = section.querySelector('button[data-example-src]');
        const key = new URL(run.dataset.exampleSrc, location.href).searchParams.get('example');
        const source = posters[key];
        if (!source?.startsWith('data:image/png;base64,')) continue;
        const image = element('img', 'example-poster');
        image.alt = key.split('#').pop() + ' の初期画面（静止画）';
        image.width = 320;
        image.height = 180;
        image.src = source;
        const placeholder = section.querySelector('.example-placeholder');
        if (section.classList.contains('swatch')) {
            image.alt = '';
            placeholder.replaceChildren(image);
            if (!navigator.gpu) {
                placeholder.disabled = true;
                placeholder.title = '静止画（操作には WebGPU が必要です）';
                placeholder.setAttribute('aria-label', section.getAttribute('aria-label') + '（静止画）');
            }
            continue;
        }
        const caption = key.startsWith('features/animation/')
            ? '初期画面（静止画） · 「実行」でプレイヤーを開き、「再生」で動かします'
            : '初期画面（静止画） · 「実行」で操作できます';
        placeholder?.replaceChildren(image, element('span', '', caption));
    }
}

// A catalog card is a real Wasm control on demand, not an HTML facsimile.
// Keep the first frame (or an explicit launch target) usable without preloading a GPU.
function prepareSwatch(section, code, run, index, label) {
    const caption = section.previousElementSibling;
    const heading = caption.previousElementSibling;
    const toggle = element('button', 'swatch-code');
    toggle.type = 'button';
    toggle.title = 'コードを表示';
    toggle.setAttribute('aria-label', label + 'のコードを表示');
    toggle.setAttribute('aria-expanded', 'false');
    const icon = element('i', 'bi bi-code-slash');
    icon.ariaHidden = 'true';
    toggle.append(icon);
    heading.before(toggle);

    const source = element('div', 'example-code is-expanded');
    source.id = 'swatch-source-' + index;
    source.hidden = true;
    const actions = element('div', 'example-tools');
    const copy = element('button', '', 'コピー');
    copy.type = 'button';
    const link = element('a', 'example-link', '別画面で開く ↗');
    link.target = '_blank';
    link.rel = 'noopener';
    link.href = run.dataset.exampleSrc;
    const stop = element('button', 'example-stop', '停止');
    stop.type = 'button';
    stop.hidden = true;
    actions.append(link, stop, copy);
    source.append(actions, code);
    const verification = section.nextElementSibling;
    if (verification?.matches('details.example-verification')) source.append(verification);
    toggle.setAttribute('aria-controls', source.id);
    toggle.addEventListener('click', () => {
        source.hidden = !source.hidden;
        toggle.setAttribute('aria-expanded', String(!source.hidden));
        toggle.title = source.hidden ? 'コードを表示' : 'コードを閉じる';
        toggle.setAttribute('aria-label', label + 'の' + toggle.title);
    });

    const status = element('output', 'example-status');
    status.setAttribute('aria-live', 'polite');
    copy.addEventListener('click', () => copySource(code, status));
    const preview = element('div', 'example-preview');
    run.className = 'example-placeholder';
    run.textContent = '見本を表示';
    run.setAttribute('aria-label', label + 'を操作する（WebGPU）');
    preview.append(run);
    section.classList.add('swatch');
    section.setAttribute('aria-label', label + 'の見本');
    section.replaceChildren(preview, status, source);
    caption.classList.add('swatch-caption');
}

async function copySource(code, status) {
    try {
        await navigator.clipboard.writeText(code.querySelector('code').textContent);
        status.textContent = 'コードをコピーしました。';
    } catch {
        status.textContent = 'コピーできませんでした。コードを選択してコピーしてください。';
    }
}


const audioLesson = location.pathname.startsWith('/guides/audio/lessons/');
const panelLesson = audioLesson || location.pathname.startsWith('/guides/input/');
function enhanceExamples() {
    for (const [index, section] of [...document.querySelectorAll('.example')].entries()) {
        const code = section.nextElementSibling;
        if (!code?.matches('pre') || !code.querySelector('code.language-csharp, code.lang-csharp')) continue;
        const run = section.querySelector('button[data-example-src]');
        const hint = section.querySelector('p');
        const id = new URL(run.dataset.exampleSrc, location.href).searchParams.get('example').split('#').pop();
        if (/^\/guides\/ui\/components\/[^/]+\/(index\.html)?$/.test(location.pathname)) {
            // Existing examples use a dark, full-height viewport. Centered
            // comparison rows leave a known empty margin above and below.
            if (!id.startsWith('look-')) section.classList.add('swatch-original');
            if (!['look-basic', 'look-style', 'look-color', 'look-size', 'look-icon', 'look-disabled', 'look-state', 'look-value'].includes(id)) {
                section.classList.add('swatch-tall');
            }
            const title = section.previousElementSibling.previousElementSibling.textContent.trim();
            prepareSwatch(section, code, run, index, title);
            continue;
        }
        const status = element('output', 'example-status');
        status.setAttribute('aria-live', 'polite');
        const header = element('div', 'example-header');
        const filename = element('span', 'example-file', id + '.cs');
        filename.append(element('span', 'example-badge', 'C# · 読み取り専用'));
        const tools = element('div', 'example-tools');
        const copy = element('button', '', 'コピー');
        copy.type = 'button';
        copy.setAttribute('aria-label', id + 'のコードをコピー');
        copy.addEventListener('click', () => copySource(code, status));
        tools.append(copy);
        header.append(filename, tools);
        const editor = element('div', 'example-code');
        editor.id = 'example-code-' + index;
        editor.append(code);
        const expand = element('button', 'example-code-toggle', 'コードをすべて表示');
        expand.type = 'button';
        expand.setAttribute('aria-expanded', 'false');
        expand.setAttribute('aria-controls', editor.id);
        expand.addEventListener('click', () => {
            const expanded = editor.classList.toggle('is-expanded');
            expand.setAttribute('aria-expanded', String(expanded));
            expand.textContent = expanded ? 'コードを折りたたむ' : 'コードをすべて表示';
        });
        editor.append(expand);
        const previewHeader = element('div', 'example-preview-header');
        const actions = element('div', 'example-tools');
        run.textContent = '▶ 実行';
        run.setAttribute('aria-label', id + 'を実行');
        const link = element('a', 'example-link', '別画面で開く ↗');
        link.href = run.dataset.exampleSrc;
        link.target = '_blank';
        link.rel = 'noopener';
        const stop = element('button', 'example-stop', '停止');
        stop.type = 'button';
        stop.hidden = true;
        actions.append(link, stop, run);
        previewHeader.append(element('span', 'example-preview-label', 'プレビュー'), actions);
        const preview = element('div', 'example-preview');
        const placeholder = element('div', 'example-placeholder');
        placeholder.append(element('strong', '', 'このサンプルを試す'));
        placeholder.append(element('span', '', audioLesson
            ? 'WebGPU 不要。「実行」だけでは鳴りません。端末の音量を下げてから、見本の再生ボタンを押してください。'
            : hint?.textContent || 'WebGPU対応ブラウザーで実行できます。'));
        preview.append(placeholder);
        const lesson = panelLesson || location.pathname.startsWith('/guides/animation/');
        if (panelLesson) {
            section.classList.add('panel-lesson', audioLesson ? 'audio-lesson' : 'input-lesson');
            previewHeader.firstChild.textContent = 'Playground';
        }
        if (lesson || location.pathname.startsWith('/guides/ui/')) {
            if (lesson) {
                // A single disclosure reveals the full, runnable source.
                editor.classList.add('is-expanded');
                expand.remove();
            }
            const disclosure = element('details', 'guide-source');
            disclosure.append(element('summary', '', 'C# コードを表示'), header, editor);
            section.replaceChildren(previewHeader, preview, status, disclosure);
        } else {
            section.replaceChildren(header, editor, previewHeader, preview, status);
        }
        section.setAttribute('aria-label', id + 'のソースコードとプレビュー');
    }
}
enhanceExamples();
showPosters().catch(() => {}); // Missing posters never block interaction.
const playground = document.querySelector('article h2#playground');
// Input and audio lessons have their own C# controls, not a widget property editor.
if (playground && !panelLesson) {
    import('./playground.js').then(module => module.mount(playground));
}
warmOnApproach();
// A deep link into a folded local example should reveal the target, not a blank section.
function revealTarget() {
    const target = document.querySelector(':target');
    if (!target) return;
    const details = target.closest('details');
    if (!details) return;
    for (let node = details; node; node = node.parentElement.closest('details')) node.open = true;
    target.scrollIntoView();
}
revealTarget();
window.addEventListener('hashchange', revealTarget);
new MutationObserver(() => {
    for (const inline of document.querySelectorAll('.example-inline')) {
        inline.dataset.theme = document.documentElement.dataset.bsTheme || 'light';
    }
    for (const frame of document.querySelectorAll('.example iframe')) {
        frame.contentWindow.postMessage({ type: 'lumyte-docs-theme', theme: document.documentElement.dataset.bsTheme }, location.origin);
    }
}).observe(document.documentElement, { attributes: true, attributeFilter: ['data-bs-theme'] });

const previewSelector = 'iframe, .example-inline';
const controller = view => view.contentWindow ?? view;
const content = view => view.contentDocument ?? view.shadowRoot;
const resultOf = view => view && content(view)?.querySelector('#status')?.dataset.result;

async function stopPreview(frame) {
    // Like reset, use the same-origin function directly. A hidden WebKit
    // frame can finish stopping without delivering a postMessage reply.
    const child = controller(frame);
    let timer;
    try {
        await Promise.race([
            child.stopDocumentationExample(),
            new Promise((_, reject) => {
                timer = setTimeout(() => reject(new Error('例の停止を確認できません。読み込み完了後に再試行してください。')), 15000);
            }),
        ]);
    } finally {
        clearTimeout(timer);
    }
}
// Touch browsers use the guide's own window and runtime, just like the
// numeric Playground controls. No cross-window Wasm/graphics objects.
async function launchInline(view, preview, url, kind) {
    view.className = 'example-inline';
    view.setAttribute('role', 'group');
    view.setAttribute('aria-label', view.title);
    preview.append(view);
    let timer;
    try {
        const startup = import('/interactive/inline.js').then(({ mountInline }) =>
            mountInline(view, kind, url.searchParams, globalThis.lumytePreviewRuntime));
        await Promise.race([
            startup,
            new Promise((_, reject) => {
                timer = setTimeout(() => reject(new Error('起動が完了しませんでした。別画面でもお試しください。')), 90000);
            }),
        ]);
    } finally {
        clearTimeout(timer);
    }
}

// Observe the host status rather than iframe.load: the module and first GPU
// submission can finish well after load, including on the standalone hosts.
function launch(frame, preview) {
    return new Promise((resolve, reject) => {
        let observer;
        const timeout = setTimeout(() => finish(new Error('起動が完了しませんでした。再試行してください。')), 90000);
        function finish(error) {
            clearTimeout(timeout);
            observer?.disconnect();
            if (error) reject(error);
            else resolve();
        }
        frame.addEventListener('load', () => {
            const status = frame.contentDocument?.querySelector('#status');
            if (!status) return finish(new Error('プレビューを読み込めませんでした。'));
            function check() {
                if (status.dataset.result === 'ready') finish();
                else if (status.dataset.result === 'failed') finish(new Error(status.textContent));
            }
            observer = new MutationObserver(check);
            observer.observe(status, { attributes: true, attributeFilter: ['data-result'] });
            check();
        }, { once: true });
        preview.append(frame);
    });
}

document.addEventListener('click', async event => {
    const action = event.target.closest('button[data-example-src], button.example-stop');
    if (!action || action.disabled) return;
    event.preventDefault();
    const section = action.closest('.example');
    const button = section.querySelector('button[data-example-src]');
    const stop = section.querySelector('.example-stop');
    const preview = section.querySelector('.example-preview');
    const placeholder = preview.querySelector('.example-placeholder');
    const output = section.querySelector('output');
    const swatch = section.classList.contains('swatch');
    const previous = preview.querySelector(previewSelector);
    // Save the original point: launching Wasm must not swallow the first tap.
    const bounds = swatch && button.querySelector('img')?.getBoundingClientRect();
    const point = bounds && event.detail
        ? [(event.clientX - bounds.left) * 320 / bounds.width, (event.clientY - bounds.top) * 180 / bounds.height]
        : [160, 90];
    button.disabled = stop.disabled = true;
    output.textContent = '';
    try {
        if (previous) {
            const child = controller(previous);
            const result = resultOf(previous);
            if (action === button && result === 'ready' && child.resetDocumentationExample) {
                await child.resetDocumentationExample();
                return;
            }
            if (result !== 'stopped' && child.documentationReady) await stopPreview(previous);
            previous.remove();
            if (action === stop) return;
        }
        const url = new URL(button.dataset.exampleSrc, location.href);
        const inline = url.pathname === '/interactive/index.html'
            && (navigator.maxTouchPoints > 0 || matchMedia('(any-pointer: coarse)').matches);
        const frame = document.createElement(inline ? 'div' : 'iframe');
        frame.title = 'Lumyte interactive example';
        url.searchParams.set('theme', document.documentElement.dataset.bsTheme || 'light');
        if (swatch) {
            url.searchParams.set('swatch', '1');
            frame.title = section.getAttribute('aria-label');
        }
        if (!inline) frame.src = url.href;
        preview.setAttribute('aria-busy', 'true');
        if (!swatch) button.textContent = '起動中…';
        output.textContent = 'C# を起動しています…';
        if (inline) await launchInline(frame, preview, url, section.dataset.exampleKind);
        else await launch(frame, preview);
        if (swatch) {
            if (inline) await new Promise(resolve => requestAnimationFrame(resolve));
            await controller(frame).activateSwatch(...point);
            if (!event.detail) content(frame).querySelector('canvas').focus({ preventScroll: true });
        }
        output.textContent = '';
    } catch (error) {
        output.textContent = error.message;
    } finally {
        const frame = preview.querySelector(previewSelector);
        const running = resultOf(frame) === 'ready';
        placeholder.hidden = running;
        if (frame && !running) {
            // A failed launch may already own a surface. Release it even
            // when the reader leaves the card without pressing Retry.
            preview.setAttribute('aria-busy', 'true');
            if (controller(frame).documentationReady) {
                try { await stopPreview(frame); } catch { /* pagehide also requests cleanup */ }
            }
            frame.remove();
        }
        preview.removeAttribute('aria-busy');
        stop.hidden = !running;
        if (!swatch) button.textContent = running ? '↻ リセット' : '▶ 実行';
        if (!swatch) button.setAttribute('aria-label', section.id.slice('example-'.length) + (running ? 'をリセット' : 'を実行'));
        button.disabled = stop.disabled = false;
    }
});

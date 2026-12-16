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
    if (connection?.saveData || ['slow-2g', '2g', '3g'].includes(connection?.effectiveType)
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
        placeholder?.replaceChildren(image, element('span', '', '初期画面（静止画） · 「実行」で操作できます'));
    }
}

function enhanceExamples() {
    for (const [index, section] of [...document.querySelectorAll('.example')].entries()) {
        const code = section.nextElementSibling;
        if (!code?.matches('pre') || !code.querySelector('code.language-csharp, code.lang-csharp')) continue;
        const run = section.querySelector('button[data-example-src]');
        const hint = section.querySelector('p');
        const id = new URL(run.dataset.exampleSrc, location.href).searchParams.get('example').split('#').pop();
        const status = element('output', 'example-status');
        status.setAttribute('aria-live', 'polite');
        const header = element('div', 'example-header');
        const filename = element('span', 'example-file', id + '.cs');
        filename.append(element('span', 'example-badge', 'C# · 読み取り専用'));
        const tools = element('div', 'example-tools');
        const copy = element('button', '', 'コピー');
        copy.type = 'button';
        copy.setAttribute('aria-label', id + 'のコードをコピー');
        copy.addEventListener('click', async () => {
            try {
                await navigator.clipboard.writeText(code.querySelector('code').textContent);
                status.textContent = 'コードをコピーしました。';
            } catch {
                status.textContent = 'コピーできませんでした。コードを選択してコピーしてください。';
            }
        });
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
        placeholder.append(element('span', '', hint?.textContent || 'WebGPU対応ブラウザーで実行できます。'));
        preview.append(placeholder);
        section.replaceChildren(header, editor, previewHeader, preview, status);
        section.setAttribute('aria-label', id + 'のソースコードとプレビュー');
    }
}
enhanceExamples();
showPosters().catch(() => {}); // A missing poster never blocks an interactive example.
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
    for (const frame of document.querySelectorAll('.example iframe')) {
        frame.contentWindow.postMessage({ type: 'lumyte-docs-theme', theme: document.documentElement.dataset.bsTheme }, location.origin);
    }
}).observe(document.documentElement, { attributes: true, attributeFilter: ['data-bs-theme'] });

async function stopFrame(frame) {
    const request = crypto.randomUUID();
    await new Promise((resolve, reject) => {
        const timeout = setTimeout(() => { window.removeEventListener('message', receive); reject(new Error('例の停止を確認できません。読み込み完了後に再試行してください。')); }, 15000);
        function receive(event) {
            if (event.origin !== location.origin || event.source !== frame.contentWindow || event.data?.type !== 'lumyte-docs-stopped' || event.data.request !== request) return;
            clearTimeout(timeout); window.removeEventListener('message', receive); resolve();
        }
        window.addEventListener('message', receive);
        frame.contentWindow.postMessage({ type: 'lumyte-docs-stop', request }, location.origin);
    });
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
    if (!action) return;
    const section = action.closest('.example');
    const button = section.querySelector('button[data-example-src]');
    const stop = section.querySelector('.example-stop');
    const preview = section.querySelector('.example-preview');
    const placeholder = preview.querySelector('.example-placeholder');
    const output = section.querySelector('output');
    const previous = preview.querySelector('iframe');
    button.disabled = stop.disabled = true;
    output.textContent = '';
    try {
        if (previous) {
            const child = previous.contentWindow;
            const result = previous.contentDocument?.querySelector('#status')?.dataset.result;
            if (action === button && result === 'ready' && child.resetDocumentationExample) {
                await child.resetDocumentationExample();
                return;
            }
            if (result !== 'stopped' && child.documentationReady) await stopFrame(previous);
            previous.remove();
            if (action === stop) return;
        }
        const frame = document.createElement('iframe');
        frame.title = 'Lumyte interactive example';
        const url = new URL(button.dataset.exampleSrc, location.href);
        url.searchParams.set('theme', document.documentElement.dataset.bsTheme || 'light');
        frame.src = url.href;
        preview.setAttribute('aria-busy', 'true');
        output.textContent = 'C# を起動しています…';
        await launch(frame, preview);
        output.textContent = '';
    } catch (error) {
        output.textContent = error.message;
    } finally {
        preview.removeAttribute('aria-busy');
        const frame = preview.querySelector('iframe');
        const running = frame?.contentDocument?.querySelector('#status')?.dataset.result === 'ready';
        placeholder.hidden = running;
        if (frame && !running) {
            // A failed launch may already own a surface. Release it even
            // when the reader leaves the card without pressing Retry.
            frame.hidden = true;
            if (frame.contentWindow.documentationReady) {
                try { await stopFrame(frame); } catch { /* pagehide also requests cleanup */ }
            }
            frame.remove();
        }
        stop.hidden = !running;
        button.textContent = running ? '↻ リセット' : '▶ 実行';
        button.setAttribute('aria-label', section.id.slice('example-'.length) + (running ? 'をリセット' : 'を実行'));
        button.disabled = stop.disabled = false;
    }
});

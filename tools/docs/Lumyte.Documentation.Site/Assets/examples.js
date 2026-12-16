function element(tag, className, text) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text) node.textContent = text;
    return node;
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
        actions.append(link, run);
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
document.addEventListener('click', async event => {
    const button = event.target.closest('button[data-example-src]');
    if (!button) return;
    button.disabled = true;
    const section = button.closest('.example');
    try {
        const previous = section.querySelector('iframe');
        if (previous) { await stopFrame(previous); previous.remove(); }
        const frame = document.createElement('iframe');
        frame.title = 'Lumyte interactive example';
        const url = new URL(button.dataset.exampleSrc, location.href);
        url.searchParams.set('theme', document.documentElement.dataset.bsTheme || 'light');
        frame.src = url.href;
        frame.loading = 'lazy';
        const preview = section.querySelector('.example-preview') || section;
        preview.querySelector('.example-placeholder')?.remove();
        preview.append(frame);
        button.textContent = '↻ 再起動';
        button.setAttribute('aria-label', 'サンプルを再起動');
    } catch (error) {
        let output = section.querySelector('output');
        if (!output) { output = document.createElement('output'); section.append(output); }
        output.textContent = String(error);
    } finally { button.disabled = false; }
});

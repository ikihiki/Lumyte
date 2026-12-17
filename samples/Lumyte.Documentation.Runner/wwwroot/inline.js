// Touch browsers: create the surface and run .NET in the same document as
// Playground. Keep the sample's DOM, styles, state and input local to the card.
export async function mountInline(host, kind, parameters, loadRuntime) {
    if (kind !== 'signals' && kind !== 'drawing2d') throw new Error('不明な実行例です。');
    const root = host.attachShadow({ mode: 'open' });
    const body = document.createElement('div');
    body.className = 'preview-body';
    body.innerHTML = kind === 'signals'
        ? `<main><div id="actions" role="group" aria-label="サンプルを操作"></div>
            <dl id="values" aria-label="C#の現在値"></dl>
            <section id="history" hidden><h2>観測ログ（直近12件）</h2><ol id="log"></ol></section></main>`
        : '<canvas width="320" height="180" tabindex="0" aria-label="操作できる2D描画領域"></canvas>';
    const status = document.createElement('output');
    status.id = 'status';
    status.dataset.result = 'loading';
    status.setAttribute('aria-live', 'polite');
    body.append(status);
    const css = document.createElement('link');
    css.rel = 'stylesheet';
    css.href = new URL(`./${kind}/host.css`, import.meta.url).href;
    const loaded = new Promise((resolve, reject) => {
        css.onload = resolve;
        css.onerror = () => reject(new Error('見本のスタイルを読み込めませんでした。'));
    });
    root.append(css, body);
    const [{ mount }] = await Promise.all([import(`./${kind}/preview.js`), loaded]);
    if (!host.isConnected) return;
    mount(root, host, parameters, loadRuntime);
    await host.documentationReady;
    if (status.dataset.result !== 'ready') throw new Error(status.textContent);
}

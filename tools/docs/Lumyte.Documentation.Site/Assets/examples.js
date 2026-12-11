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
        frame.title = 'Lumyte interactive example'; frame.src = button.dataset.exampleSrc;
        frame.loading = 'lazy'; section.append(frame); button.textContent = '再起動';
    } catch (error) {
        let output = section.querySelector('output');
        if (!output) { output = document.createElement('output'); section.append(output); }
        output.textContent = String(error);
    } finally { button.disabled = false; }
});

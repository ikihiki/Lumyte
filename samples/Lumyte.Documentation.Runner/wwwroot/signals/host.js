import { loadRuntime } from '../preview-runtime.js';

const parameters = new URLSearchParams(location.search);
const theme = parameters.get('theme');
if (['light', 'dark'].includes(theme)) document.documentElement.dataset.theme = theme;
const status = document.querySelector('#status');
let session, stopped = false, queue = Promise.resolve();
function fail(error) {
    status.dataset.result = 'failed';
    status.textContent = String(error);
    console.error(error);
}
function render(json) {
    const state = JSON.parse(json);
    const values = document.querySelector('#values');
    values.replaceChildren();
    for (const [label, value] of Object.entries(state.Values)) {
        const term = document.createElement('dt'); term.textContent = label;
        const description = document.createElement('dd'); description.textContent = value;
        values.append(term, description);
    }
    const actions = document.querySelector('#actions');
    if (!actions.children.length) for (const action of state.Actions) {
        const button = document.createElement('button');
        button.type = 'button'; button.dataset.action = action.Id; button.textContent = action.Label;
        button.addEventListener('click', () => invoke(action.Id));
        actions.append(button);
    }
    const log = document.querySelector('#log'); log.replaceChildren();
    for (const line of state.Log) { const item = document.createElement('li'); item.textContent = line; log.append(item); }
    document.querySelector('#history').hidden = !state.Log.length;
    globalThis.signalDocumentationState = state;
    status.dataset.result = 'ready'; status.textContent = 'C# · WebGPU不要';
}
const ready = (async () => {
    globalThis.lumyteDocumentationKey = parameters.get('example');
    session = (await loadRuntime()).signals(globalThis.lumyteDocumentationKey);
    render(session.snapshot());
})();
function invoke(id) {
    queue = queue.then(async () => {
        await ready;
        if (!stopped) render(session.invoke(id));
    }).catch(fail);
    globalThis.documentationPending = queue;
}
globalThis.stopDocumentationExample = stop;
globalThis.resetDocumentationExample = () => {
    queue = queue.then(async () => {
        await ready;
        if (!stopped) render(session.reset());
    }).catch(fail);
    return queue;
};
async function stop() {
    await ready.catch(() => {}); await queue;
    if (!stopped) { stopped = true; session?.stop(); status.dataset.result = 'stopped'; }
}
window.addEventListener('message', event => {
    if (event.source !== parent || event.origin !== location.origin) return;
    if (event.data?.type === 'lumyte-docs-theme' && ['light', 'dark'].includes(event.data.theme)) {
        document.documentElement.dataset.theme = event.data.theme;
    } else if (event.data?.type === 'lumyte-docs-stop') {
        stop().then(() => parent.postMessage({type:'lumyte-docs-stopped', request:event.data.request}, location.origin)).catch(fail);
    }
});
window.addEventListener('pagehide', event => { if (!event.persisted) stop().catch(() => {}); });
globalThis.documentationReady = ready;
ready.catch(fail);

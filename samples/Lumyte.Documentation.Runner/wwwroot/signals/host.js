import { dotnet } from '../_framework/dotnet.js';

const parameters = new URLSearchParams(location.search);
const theme = parameters.get('theme');
if (['light', 'dark'].includes(theme)) document.documentElement.dataset.theme = theme;
const status = document.querySelector('#status');
let exports, stopped = false, queue = Promise.resolve();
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
    status.dataset.result = 'ready'; status.textContent = 'C# Signals · WebGPU不要';
}
const ready = (async () => {
    globalThis.lumyteDocumentationKey = parameters.get('example');
    const runtime = await dotnet.create();
    exports = (await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName)).Lumyte.Documentation.Signals.Browser.Program;
    const exitCode = await runtime.runMain();
    if (exitCode !== 0) throw new Error(`Signals initialization failed: ${exitCode}`);
    render(exports.Snapshot());
})();
function invoke(id) {
    queue = queue.then(async () => {
        await ready;
        if (!stopped) render(exports.Invoke(id));
    }).catch(fail);
    globalThis.documentationPending = queue;
}
async function stop() {
    await ready.catch(() => {}); await queue;
    if (!stopped) { exports?.Stop(); stopped = true; status.dataset.result = 'stopped'; }
}
window.addEventListener('message', event => {
    if (event.source !== parent || event.origin !== location.origin) return;
    if (event.data?.type === 'lumyte-docs-theme' && ['light', 'dark'].includes(event.data.theme)) {
        document.documentElement.dataset.theme = event.data.theme;
    } else if (event.data?.type === 'lumyte-docs-stop') {
        stop().then(() => parent.postMessage({type:'lumyte-docs-stopped', request:event.data.request}, location.origin)).catch(fail);
    }
});
window.addEventListener('pagehide', () => { stop().catch(() => {}); });
globalThis.documentationReady = ready;
ready.catch(fail);

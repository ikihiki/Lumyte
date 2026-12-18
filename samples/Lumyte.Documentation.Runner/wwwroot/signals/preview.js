// One controller per example, whether its DOM belongs to a standalone
// document, a desktop iframe or an inline preview in the guide.
export function mount(root, host, parameters, loadRuntime) {
    const lifetime = new AbortController();
    const { signal } = lifetime;
    const container = root.host ?? root.documentElement;
    const theme = parameters.get('theme');
    if (['light', 'dark'].includes(theme)) container.dataset.theme = theme;
    const status = root.querySelector('#status');
    let pad, audio, session, stopped = false, queue = Promise.resolve();
    function fail(error) {
        status.dataset.result = 'failed';
        status.textContent = String(error);
        console.error(error);
    }
    function render(json) {
        const state = JSON.parse(json);
        const values = root.querySelector('#values');
        values.replaceChildren();
        for (const [label, value] of Object.entries(state.Values)) {
            const term = document.createElement('dt'); term.textContent = label;
            const description = document.createElement('dd'); description.textContent = value;
            values.append(term, description);
        }
        const actions = root.querySelector('#actions');
        if (!actions.children.length) for (const action of state.Actions) {
            const button = document.createElement('button');
            button.type = 'button'; button.dataset.action = action.Id; button.textContent = action.Label;
            button.addEventListener('click', () => invoke(action.Id));
            actions.append(button);
        }
        const log = root.querySelector('#log'); log.replaceChildren();
        for (const line of state.Log) { const item = document.createElement('li'); item.textContent = line; log.append(item); }
        root.querySelector('#history').hidden = !state.Log.length;
        pad?.update(state);
        audio?.update(state.Audio);
        host.signalDocumentationState = state;
        status.dataset.result = 'ready'; status.textContent = 'C# · WebGPU不要';
    }
    const ready = (async () => {
        host.lumyteDocumentationKey = parameters.get('example');
        session = await (await loadRuntime()).signals(host.lumyteDocumentationKey);
        const initial = session.snapshot();
        const state = JSON.parse(initial);
        if (state.Audio) {
            const { mountAudio } = await import('./audio.js');
            audio = mountAudio(root, state.Audio, session, render, fail, signal);
        }
        if (state.Controls) {
            const { mountInput } = await import('./input.js');
            pad = mountInput(root, state, (...args) => {
                queue = queue.then(() => {
                    if (!stopped) render(session.input(...args));
                }).catch(fail);
                host.documentationPending = queue;
            }, signal);
        }
        render(initial);
    })();
    function invoke(id) {
        if (audio) {
            host.documentationPending = audio.invoke(id);
            return;
        }
        queue = queue.then(async () => {
            await ready;
            if (!stopped) render(session.invoke(id));
        }).catch(fail);
        host.documentationPending = queue;
    }
    host.stopDocumentationExample = stop;
    host.resetDocumentationExample = () => {
        queue = queue.then(async () => {
            await ready;
            if (!stopped) {
                pad?.reset();
                audio?.cancel();
                render(await session.reset());
            }
        }).catch(fail);
        return queue;
    };
    async function stop() {
        await ready.catch(() => {}); await queue;
        if (!stopped) {
            stopped = true;
            lifetime.abort();
            session?.stop();
            status.dataset.result = 'stopped';
        }
    }
    if (root === document) window.addEventListener('message', event => {
        if (event.source !== parent || event.origin !== location.origin) return;
        if (event.data?.type === 'lumyte-docs-theme' && ['light', 'dark'].includes(event.data.theme)) {
            container.dataset.theme = event.data.theme;
        } else if (event.data?.type === 'lumyte-docs-stop') {
            stop().then(() => parent.postMessage({type:'lumyte-docs-stopped', request:event.data.request}, location.origin)).catch(fail);
        }
    }, { signal });
    window.addEventListener('pagehide', event => { if (!event.persisted) stop().catch(() => {}); }, { signal });
    host.documentationReady = ready;
    ready.catch(error => { session?.stop(); fail(error); });
}

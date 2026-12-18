// One module instance in the guide page. A standalone preview can own its
// own instance too; never depend on access to a cross-origin parent.
let loading;
export function loadRuntime() {
    if (window.frameElement?.closest('.example') && typeof parent.lumytePreviewRuntime === 'function') {
        return parent.lumytePreviewRuntime();
    }
    return loading ??= createRuntime().catch(error => { loading = undefined; throw error; });
}

async function createRuntime() {
    const { dotnet } = await import('./_framework/dotnet.js');
    // .NET 10.0.14: after repeated text-heavy redraws, optimized traces can
    // corrupt glyph data (see the product round-trip test in verify.mjs).
    // Scope the workaround to this preview runtime, not standalone apps.
    const runtime = await dotnet.withRuntimeOptions(['--no-jiterpreter-traces-enabled']).create();
    const exports = (await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName)).Lumyte.Documentation;
    const drawing = exports.Drawing2D.Browser.Program;
    const signals = exports.Signals.Browser.Program;
    const module = new URL('./lumyte-graphics.js', import.meta.url).href;
    let nextId = 0;
    // Renderer2D is shared. Never hold the queue while waiting for an iframe's
    // animation frame (a scrolled-out iframe can be throttled indefinitely).
    let queue = Promise.resolve();
    function serialize(work) {
        const result = queue.then(work);
        queue = result.catch(() => {});
        return result;
    }
    return {
        controls: key => JSON.parse(drawing.Controls('playground:' + key)),
        async drawing(key, context) {
            const id = ++nextId;
            // Only the animation host explicitly requests a surface-free session.
            await serialize(() => context === null
                ? drawing.OpenMotion(id, key)
                : drawing.OpenAsync(id, key, module, context));
            return {
                input: (...args) => serialize(() => drawing.InputAsync(id, ...args)),
                interact: (...args) => serialize(() => drawing.InteractAsync(id, ...args)),
                play: (...args) => serialize(() => drawing.PlayAsync(id, ...args)),
                stop: () => serialize(() => drawing.Stop(id)),
            };
        },
        async signals(key) {
            const id = ++nextId;
            async function open() {
                if (signals.Open(id, key)) {
                    try {
                        await signals.AttachAudioAsync(id, new URL('./lumyte-audio.js', import.meta.url).href);
                    } catch (error) {
                        signals.Stop(id);
                        throw error;
                    }
                }
            }
            await open();
            return {
                resume: () => signals.ResumeAudioAsync(id),
                setAudio: (name, value) => signals.SetAudio(id, name, value),
                silence: () => signals.Silence(id),
                snapshot: () => signals.Snapshot(id),
                invoke: action => signals.Invoke(id, action),
                input: (...args) => signals.Input(id, ...args),
                async reset() {
                    signals.Stop(id);
                    await open();
                    return signals.Snapshot(id);
                },
                stop: () => signals.Stop(id),
            };
        },
    };
}

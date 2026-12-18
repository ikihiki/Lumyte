import { bindLiteral } from './literal.js';

// Only the C# voice snapshots drive the meters. Do not run a second JS clock.
export function mountAudio(root, initial, session, render, fail, signal) {
    const actions = root.querySelector('#actions');
    const pad = document.createElement('section');
    pad.className = 'audio-pad';
    actions.after(pad);
    const status = root.querySelector('#status');
    function add(parent, tag, text) {
        const node = document.createElement(tag);
        if (text) node.textContent = text;
        parent.append(node);
        return node;
    }
    const playback = { Playing:'再生中', Stopped:'停止', Paused:'一時停止中', Completed:'再生終了' };
    const output = add(pad, 'small');
    const meters = initial.Tracks.map(track => {
        const row = add(pad, 'div');
        const name = add(row, 'strong', track.Label);
        const time = add(row, 'span');
        const bar = add(row, 'progress');
        bar.setAttribute('aria-label', track.Label + 'の再生位置');
        bar.max = track.Frames;
        const info = add(row, 'small');
        return current => {
            name.textContent = current.Label + ' · ' + playback[current.State];
            time.textContent = (current.Position / current.Rate).toFixed(2) + ' / ' + (current.Frames / current.Rate).toFixed(2) + ' 秒';
            bar.value = current.Position;
            info.textContent = current.Position + ' fr · Gain ' + current.Gain.toFixed(2) + (current.Loop ? ' · ループ' : '');
        };
    });
    let timer, generation = 0, resetting = false;
    const sliders = initial.Settings.map(setting => {
        const label = add(pad, 'label', setting.Label);
        const value = add(label, 'b');
        const slider = add(label, 'input');
        slider.type = 'range';
        slider.min = setting.Min;
        slider.max = setting.Max;
        slider.step = setting.Step;
        slider.dataset.name = setting.Name;
        slider.setAttribute('aria-label', setting.Label);
        const code = bindLiteral(root, signal, 'int', setting);
        slider.oninput = () => {
            if (resetting || signal.aborted) return;
            try { render(session.setAudio(setting.Name, slider.valueAsNumber)); }
            catch (error) { fail(error); }
        };
        return current => {
            slider.value = value.textContent = String(current.Value);
            code?.(current.Value);
        };
    });
    function cancel() {
        clearTimeout(timer);
        generation++;
        resetting = true;
    }
    function silence() {
        if (resetting || signal.aborted) return;
        generation++;
        try { render(session.silence()); } catch (error) { fail(error); }
    }
    signal.addEventListener('abort', cancel, {once:true});
    document.addEventListener('visibilitychange', () => { if (document.hidden) silence(); }, {signal});
    window.addEventListener('pagehide', silence, {signal});
    return {
        cancel,
        async invoke(id) {
            if (resetting || signal.aborted) return;
            const request = ++generation;
            try {
                // Resume in the click handler, not after a timer or a Wasm download.
                if (initial.Play.includes(id)) await session.resume();
                if (request === generation) render(session.invoke(id));
            } catch (error) {
                if (request !== generation) return;
                clearTimeout(timer);
                status.textContent = '音声操作に失敗しました。出力設定を確認して再試行してください。' + error;
            }
        },
        update(state) {
            resetting = false;
            clearTimeout(timer);
            output.textContent = 'Web Audio · ' + state.Output + ' ／ 端末の音量を下げてから再生してください';
            state.Tracks.forEach((track, i) => meters[i](track));
            state.Settings.forEach((setting, i) => sliders[i](setting));
            if (state.Tracks.some(t => t.State === 'Playing')) {
                timer = setTimeout(() => {
                    try { render(session.snapshot()); } catch (error) { fail(error); }
                }, 100);
            }
        },
    };
}

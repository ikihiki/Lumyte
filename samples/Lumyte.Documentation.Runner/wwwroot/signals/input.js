// Browser events and the on-screen controls produce the same input samples.
// Mapping, correction, the lesson clock and recognition live in C#.
export function mountInput(root, initial, send, signal) {
    const keys = new Set(initial.Controls.split(' '));
    const options = {signal};
    const pad = document.createElement('section');
    pad.className = 'input-pad';
    pad.tabIndex = 0;
    pad.setAttribute('aria-label', '入力モニターの操作欄');
    const add = (parent, tag, text = '') => {
        const el = document.createElement(tag);
        el.textContent = text;
        parent.append(el);
        return el;
    };
    const clamp = x => Math.max(0, Math.min(1, x));
    const actions = root.querySelector('#actions');
    actions.before(pad);
    const note = add(pad, 'p');
    const row = add(pad, 'div');
    row.className = 'input-keys';
    let last = performance.now(), timer, listening = false, poll, until = 0;
    const buttons = new Map(), held = new Map(), contacts = new Map();
    function input(code, x = 0, y = 0, contact = 0, pressure = 0) {
        const now = performance.now();
        send(code, x, y, keys.has('Manual') ? 0 : now - last, contact, pressure);
        last = now;
        if (keys.has('Clock') && code !== 'Tick' && code !== 'Blur') wake();
    }
    function wake() {
        until = performance.now() + 1200;
        if (timer) return;
        timer = setInterval(() => {
            if (!held.size && performance.now() > until) {
                clearInterval(timer);
                timer = undefined;
            } else input('Tick');
        }, 40);
    }
    function down(source, code) {
        if (held.has(source)) return;
        if (![...held.values()].includes(code)) input(code, 1);
        held.set(source, code);
        buttons.get(code)?.setAttribute('aria-pressed', 'true');
    }
    function up(source) {
        const code = held.get(source);
        if (!held.delete(source) || [...held.values()].includes(code)) return;
        input(code);
        buttons.get(code)?.setAttribute('aria-pressed', 'false');
    }
    const physical = new Map();
    const directions = [...'WASD'].every(key => keys.has(key)) ? add(row, 'div') : null;
    if (directions) directions.className = 'input-wasd';
    for (const code of keys) {
        if (!/^(?:[A-Z]|Space|Escape|Arrow(?:Left|Right|Up|Down)|South|Start)$/.test(code)) continue;
        if (code !== 'South' && code !== 'Start') physical.set(code.length === 1 ? 'Key' + code : code, code);
        const button = add(directions && [...'WASD'].includes(code) ? directions : row, 'button', code);
        button.type = 'button';
        button.dataset.key = code;
        button.setAttribute('aria-pressed','false');
        buttons.set(code, button);
        button.onpointerdown = event => {
            if (event.button !== 0) return;
            event.preventDefault();
            pad.focus({preventScroll:true});
            button.setPointerCapture(event.pointerId);
            down(event.pointerId, code);
        };
        button.onpointerup = button.onpointercancel = button.onlostpointercapture = event => up(event.pointerId);
        button.onclick = event => {
            if (event.detail !== 0) return;
            down('activate', code);
            up('activate');
        };
    }
    note.textContent = physical.size
        ? '画面のキーを押すか、ここを選んでキーボードから入力'
        : '画面で操作 · 実機なしでも試せます';
    pad.onkeydown = event => {
        const code = physical.get(event.code);
        if (!code || event.target.matches('input, button') || event.isComposing || event.ctrlKey || event.metaKey || event.altKey) return;
        event.preventDefault();
        if (!event.repeat) down(event.code, code);
    };
    pad.onkeyup = event => up(event.code);

    const mode = ['Mouse', 'Touch', 'Pen', 'Stick', 'Player'].find(key => keys.has(key));
    let area, pointer;
    if (mode) {
        area = add(pad, 'div');
        area.className = 'input-field';
        if (mode === 'Pen') area.classList.add('input-pen');
        area.setAttribute('role','img');
        area.setAttribute('aria-label', {Mouse:'クリックとドラッグ', Pen:'筆圧の操作面', Touch:'タッチ操作面', Stick:'左スティック', Player:'移動するプレイヤー'}[mode]);
        pointer = add(area, 'i');
        function position(node, x, y) {
            node.style.left = clamp(x) * 100 + '%';
            node.style.top = clamp(y) * 100 + '%';
        }
        function point(event, phase) {
            const id = event.pointerId;
            const box = area.getBoundingClientRect();
            const x = clamp((event.clientX - box.left) / box.width);
            const y = clamp((event.clientY - box.top) / box.height);
            const end = phase === 'Ended' || phase === 'Canceled';
            const dot = contacts.get(id) ?? pointer;
            position(dot, x, y);
            if (mode === 'Mouse') {
                input('Move', x * 320, y * 160);
                if (phase === 'Began') down(id, 'Mouse');
                if (end) up(id);
            } else if (mode === 'Stick') {
                input('Stick', end ? 0 : 2 * x - 1, end ? 0 : 2 * y - 1);
                if (end) position(pointer, .5, .5);
            } else if (mode === 'Pen') {
                const name = {Began:'Down', Ended:'Up'}[phase] ?? phase;
                input('Pen.' + name, x * 320, y * 160, id, event.pointerType === 'pen' ? event.pressure : x);
            } else input('Touch.' + phase, x * 320, y * 160, id, event.pressure);
            if (end) {
                contacts.delete(id);
                if (dot !== pointer) dot.remove();
            }
        }
        if (mode !== 'Player') {
            area.onpointerdown = event => {
                if (event.button !== 0 || (mode !== 'Touch' && contacts.size)) return;
                event.preventDefault();
                pad.focus({preventScroll:true});
                area.setPointerCapture(event.pointerId);
                contacts.set(event.pointerId, mode === 'Touch' ? add(area, 'i') : pointer);
                point(event, 'Began');
            };
            area.onpointermove = event => {
                if (contacts.has(event.pointerId) || mode === 'Mouse') point(event, 'Moved');
            };
            area.onpointerup = area.onpointercancel = area.onlostpointercapture = event => {
                if (contacts.has(event.pointerId)) point(event, event.type === 'pointerup' ? 'Ended' : 'Canceled');
            };
            if (mode === 'Touch') pointer.hidden = true;
        }
    }

    function range(label, min, max, step, value, apply) {
        const line = add(pad, 'label');
        const title = add(line, 'span', label);
        const number = add(line, 'b');
        const control = add(line, 'input');
        Object.assign(control, {type:'range', min, max, step, value});
        control.setAttribute('aria-label', title.textContent);
        number.textContent = value;
        control.oninput = () => {
            number.textContent = control.value;
            apply(control.valueAsNumber);
        };
        return {control, number};
    }
    let parameter, trigger;
    if (keys.has('Trigger')) trigger = range('トリガー', 0, 1, 0.01, 0, value => input('Trigger',value));
    if (initial.Range) {
        const {Label, Min, Max, Step, Value} = initial.Range;
        parameter = range(Label, Min, Max, Step, Value, value => input('Setting',value));
    }
    // Update the original code, including its copy target, without flattening
    // the syntax highlighter's spans. Standalone previews have no code pane.
    const card = (root.host ?? window.frameElement)?.closest('.example');
    function bindLiteral(type, setting) {
        const code = card?.querySelector('.example-code code');
        if (!code || !setting) return;
        const prefix = type + ' ' + setting.Name + ' = ';
        const original = String(setting.Value);
        const index = code.textContent.indexOf(prefix + original + ';');
        if (index === -1) return;
        let offset = index + prefix.length;
        const walker = code.ownerDocument.createTreeWalker(code, NodeFilter.SHOW_TEXT);
        for (let node = walker.nextNode(); node; node = walker.nextNode()) {
            if (offset >= node.length) { offset -= node.length; continue; }
            if (!node.data.slice(offset).startsWith(original)) return;
            const literal = node.splitText(offset);
            literal.splitText(original.length);
            signal.addEventListener('abort', () => {
                literal.data = original;
                const parent = literal.parentNode;
                queueMicrotask(() => parent?.normalize());
            }, {once:true});
            return value => {
                if (literal.data !== String(value)) literal.data = String(value);
            };
        }
    }
    const updateRange = bindLiteral('int', initial.Range);
    const updateToggle = bindLiteral('bool', initial.Toggle);

    let gameButton, gameNote;
    const sampled = new Map();
    function stopPad() {
        listening = false;
        cancelAnimationFrame(poll);
        sampled.clear();
        if (gameButton) {
            gameButton.textContent = '実機を使う';
            gameNote.textContent = '';
        }
    }
    function release() {
        clearInterval(timer);
        timer = undefined;
        held.clear();
        for (const button of buttons.values()) button.setAttribute('aria-pressed','false');
        for (const dot of contacts.values()) if (dot !== pointer) dot.remove();
        contacts.clear();
        stopPad();
        if (trigger) trigger.control.value = trigger.number.textContent = '0';
        if (mode === 'Stick') pointer.style.left = pointer.style.top = '50%';
    }
    function blur() {
        if (signal.aborted) return;
        release();
        input('Blur');
    }
    if (keys.has('Gamepad')) {
        gameButton = add(row, 'button', '実機を使う');
        gameButton.type = 'button';
        gameNote = add(pad, 'small');
        function read() {
            if (!listening) return;
            let device;
            try {
                device = Array.from(navigator.getGamepads()).find(p => p?.connected && p.mapping === 'standard');
            } catch {
                stopPad();
                gameNote.textContent = '実機を読み取れません。画面の操作を使ってください。';
                return;
            }
            if (!device) {
                if (sampled.size) blur();
                gameNote.textContent = listening ? '標準配列のパッドでボタンを押してください' : '接続が切れました';
            } else {
                gameNote.textContent = '実機を使用中 · 標準配列';
                for (const [key, index] of [['South',0],['Start',9]]) {
                    if (!keys.has(key)) continue;
                    if (device.buttons[index]?.pressed) down('pad'+key, key);
                    else up('pad'+key);
                }
                for (const [key, x, y] of [['Stick',device.axes[0],device.axes[1]],['Trigger',device.buttons[7]?.value,0]]) {
                    if (!keys.has(key) || !Number.isFinite(x) || !Number.isFinite(y)) continue;
                    const value = x.toFixed(2) + ',' + y.toFixed(2);
                    if (sampled.get(key) === value) continue;
                    input(key, x, y);
                    sampled.set(key, value);
                }
                sampled.set('connected', true);
            }
            if (listening) poll = requestAnimationFrame(read);
        }
        gameButton.onclick = () => {
            if (listening) { blur(); return; }
            pad.focus({preventScroll:true});
            gameButton.textContent = '実機を切断';
            listening = true;
            read();
        };
    }
    pad.addEventListener('focusout', event => {
        if (!pad.contains(event.relatedTarget) && (contacts.size || held.size || listening)) blur();
    }, options);
    window.addEventListener('blur', blur, options);
    document.addEventListener('visibilitychange', () => { if (document.hidden) blur(); }, options);
    signal.addEventListener('abort', release, {once:true});
    return {
        update(state) {
            if (state.Range) {
                const value = String(state.Range.Value);
                parameter.control.value = parameter.number.textContent = value;
                updateRange?.(value);
            }
            if (state.Toggle) updateToggle?.(state.Toggle.Value);
            // Presets and hardware pass through C# just like the on-screen controls.
            if (state.Axes) {
                if (mode === 'Stick') {
                    pointer.style.left = clamp((1 + state.Axes.X) / 2) * 100 + '%';
                    pointer.style.top = clamp((1 + state.Axes.Y) / 2) * 100 + '%';
                }
                if (trigger) {
                    trigger.control.value = state.Axes.Trigger;
                    trigger.number.textContent = trigger.control.value;
                }
            }
            if (mode === 'Pen') {
                const width = Number(state.Values['太さ (px)']);
                if (Number.isFinite(width)) area.style.setProperty('--line-width', width + 'px');
            }
            if (mode === 'Player') {
                pointer.style.left = Number(state.Values.X) / 320 * 100 + '%';
                pointer.style.top = Number(state.Values.Y) / 160 * 100 + '%';
            }
        },
        reset() { release(); last = performance.now(); },
    };
}

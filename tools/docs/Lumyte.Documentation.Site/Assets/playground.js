// Loaded only on component pages which opt in with a Playground heading.
// All labels are text, and the only inputs to .NET are data and pointer positions.
const palette = [
    ['ティール', 0.03, 0.49, 0.45],
    ['ブルー', 0.17, 0.39, 0.79],
    ['バイオレット', 0.45, 0.31, 0.75],
    ['ローズ', 0.74, 0.23, 0.33],
    ['スレート', 0.14, 0.23, 0.29],
];
const presets = ['保存', '確認', '送信', '追加', '削除', '更新', '次へ', '戻る', 'キャンセル', 'OK'];
function element(tag, className, text) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text) node.textContent = text;
    return node;
}

function button(text, icon) {
    const node = element('button', 'pg-action', text);
    node.type = 'button';
    if (icon) node.prepend(element('i', 'bi bi-' + icon));
    return node;
}

function showSnippet(code, source) {
    const parts = document.createDocumentFragment();
    const tokens = /"(?:\\.|[^"\\])*"|\b(?:true|false|null|\d+(?:\.\d+)?f?)\b|\b\w+(?=:)|\b[A-Z]\w*(?=[(.<])/g;
    let index = 0;
    for (const match of source.matchAll(tokens)) {
        parts.append(source.slice(index, match.index));
        const token = match[0];
        const kind = source[match.index + token.length] === ':' ? 'arg'
            : /^[A-Z]/.test(token) ? 'type' : 'literal';
        parts.append(element('span', 'pg-' + kind, token));
        index = match.index + token.length;
    }
    parts.append(source.slice(index));
    code.replaceChildren(parts);
}

// The generator supplies field names, types, actual constructor defaults, example values,
// enum members and the source template. These labels and limits are presentation hints only.
const hints = {
    selectedKey:'選択キー', expandedKeys:'展開', indentation:'字下げ', headerHeight:'見出しの高さ', headerWidth:'見出しの幅',
    isOpen:'開閉', title:'タイトル', isModal:'モーダル', text:'文字', isReadOnly:'読み取り専用', placement:'位置',
    strokeWidth:'線の太さ', popupSize:'ポップアップの大きさ', initialClientSize:'初期サイズ', anchor:'起点',
    width:'幅', height:'高さ', markSize:'大きさ', gap:'間隔', trackColor:'トラック', foreground:'前景色', background:'背景色',
    thumbColor:'つまみ', fill:'塗り', isOn:'オン', isChecked:'選択状態', threeState:'3状態', isExpanded:'展開',
    orientation:'方向', spacing:'間隔', min:'最小値', max:'最大値', step:'刻み幅', value:'値', isReversed:'反転',
    label:'文字', hasIcon:'アイコン', padding:'内側の余白', isEnabled:'有効', isVisible:'表示', focusable:'フォーカス',
    automationName:'読み上げ名', clipToBounds:'切り抜き', hitTestVisible:'入力判定', isPresent:'配置', color:'色',
};
const readOnly = f => f.Kind === 'event' || f.Kind === 'readonly';
const parts = text => text.split(',').map(Number);
const hex = text => '#' + parts(text).slice(0, 3).map(n => Math.round(n * 255).toString(16).padStart(2, '0')).join('');

const quote = value => JSON.stringify(value).replace(/[\u0085\u2028\u2029]/g, c => '\\u' + c.charCodeAt(0).toString(16).padStart(4, '0'));
const keys = value => [...new Set(value.split(',').map(s => s.trim()).filter(Boolean))];
const identifier = name => /^(abstract|as|base|bool|break|byte|case|catch|char|checked|class|const|continue|decimal|default|delegate|do|double|else|enum|event|explicit|extern|false|finally|fixed|float|for|foreach|goto|if|implicit|in|int|interface|internal|is|lock|long|namespace|new|null|object|operator|out|override|params|private|protected|public|readonly|ref|return|sbyte|sealed|short|sizeof|stackalloc|static|string|struct|switch|this|throw|true|try|typeof|uint|ulong|unchecked|unsafe|ushort|using|virtual|void|volatile|while)$/u.test(name) ? '@' + name : name;

function literal(field, value, story, values) {
    if (field.Kind === 'object' && value != null) {
        const args = field.Choices.map(name => {
            const child = story.Fields.find(f => f.Name === field.Name + '.' + name);
            return identifier(name) + ': ' + literal(child, values[child.Name], story, values);
        });
        return `new ${field.Type.replace('?', '')}(${args.join(', ')})`;
    }
    if (value == null) return `(${field.Type})null`;
    if (field.Kind === 'color') return `new SRgba<float>(${parts(value).map(c => `${c}f`).join(', ')})`;
    if (field.Kind === 'enum') return field.Type.replace('?', '') + '.' + identifier(value);
    if (field.Kind === 'text' || field.Kind === 'choice') return quote(value);
    if (field.Kind === 'range') return `new SliderRange(${parts(value).join(', ')})`;
    if (field.Kind === 'size') return `new Vector2(${parts(value).map(v => v + 'f').join(', ')})`;
    if (field.Kind === 'strings') return `new string[] { ${keys(value).map(quote).join(', ')} }`;
    return value + (field.Type.startsWith('float') && /[.eE]/.test(value) ? 'f' : '');
}

function snippet(story, values, full) {
    const args = [], extras = new Map();
    for (const field of story.Fields) {
        if (readOnly(field) || field.Name.includes('.')) continue;
        const value = values[field.Name];
        const formatted = literal(field, value, story, values);
        if (field.Owner === 'Story') extras.set(field.Name, formatted);
        else if (field.Explicit || value !== field.Default) args.push(`${identifier(field.Name)}: ${formatted}`);
    }
    args.push(...story.Fixed);
    // Substitute once; label text can itself contain tokens, quotes or HTML.
    const source = full ? story.Source : story.Component;
    return source.replace(/__LUMYTE_(\w+?)__/g, (token, name, index) => {
        if (name !== 'ARGS') return extras.get(name);
        const indent = source.slice(source.lastIndexOf('\n', index) + 1, index).match(/^ */)[0] + '    ';
        return args.length ? '\n' + indent + args.join(',\n' + indent) : '';
    });
}

function limits(field, values) {
    const bounds = {
        width:[1,320], height:[1,180], size:[1,144], markSize:[1,96], thickness:[1,64],
        padding:[0,16], min:[-100,100], max:[-100,100], step:[0.01,10,0.01],
        zoomSensitivity:[0.0001,0.01,0.0001], strokeWidth:[0.5,16,0.5], lineStep:[1,144], headerWidth:[0,280], headerHeight:[1,90],
        value:[Number(values.min ?? 0),Number(values.max ?? 1),Number(values.step ?? 0.01)],
    };
    const [min, max, step = 1] = bounds[field.Name.split('.').at(-1)] ?? [0, 96, field.Type === 'int' ? 1 : 0.5];
    return {min, max, step};
}

function normalize(values, key, previous) {
    if (key === 'isChecked' && values.isChecked == null) values.threeState = 'true';
    if (key === 'threeState' && values.threeState === 'false' && values.isChecked == null) values.isChecked = 'false';
    if (key === 'orientation' && values.step != null && previous !== values.orientation) {
        const {width, height} = values;
        values.width = height;
        values.height = width == null ? null : String(Math.min(156, Number(width)));
    }
    if (values.min != null && values.max != null) {
        if (Number(values.max) < Number(values.min)) values[key === 'min' ? 'max' : 'min'] = values[key];
        const min = Number(values.min), max = Number(values.max), step = Number(values.step);
        const clamp = v => {
            const next = step > 0 ? min + Math.round((v - min) / step) * step : v;
            return Number(Math.min(max, Math.max(min, next)).toFixed(8));
        };
        if (values.value != null) values.value = parts(values.value).map(clamp).join(',');
    }
    if (values.padding != null && values.label != null) {
        const inset = Number(values.padding) * 2;
        const extra = key === 'padding' ? inset - 2 * Number(previous) : 0;
        const width = [...values.label].length * 16 + (values.hasIcon === 'true' ? 32 : 12);
        if (values.width != null) values.width = String(Math.min(320, Math.max(width + inset, Number(values.width) + extra)));
        if (values.height != null) values.height = String(Math.min(180, Math.max(28 + inset, Number(values.height) + extra)));
    }
}

function editor(field, cell, values, change) {
    const {Name: name, Kind: kind, Nullable: nullable} = field;
    const input = element(kind === 'enum' || kind === 'choice' || (kind === 'boolean' && nullable) ? 'select' : 'input');
    input.name = name;
    input.id = 'pg-' + name;
    input.setAttribute('aria-label', name);
    const set = value => change(name, value);
    let refresh = () => {};
    if (input.tagName === 'SELECT') {
        const choices = kind === 'boolean' ? ['true', 'false'] : field.Choices;
        for (const choice of choices) input.add(new Option(choice, choice));
        if (nullable) input.add(new Option('null', 'null'));
        input.onchange = () => set(input.value === 'null' ? null : input.value);
    } else if (kind === 'boolean' || kind === 'object') {
        input.type = 'checkbox';
        input.onchange = () => set(kind === 'object' ? (input.checked ? 'true' : null) : String(input.checked));
        const value = element('span', 'pg-bool');
        cell.append(value);
        refresh = v => { input.checked = v === 'true'; input.disabled = kind === 'object' && !nullable; value.textContent = kind === 'object' ? (v == null ? '無効' : '有効') : v; };
    } else if (kind === 'range' || kind === 'size') {
        const range = kind === 'range';
        const labels = range ? ['下限', '上限'] : ['幅', '高さ'];
        const boxes = [input, element('input')];
        boxes.forEach((box, i) => {
            box.type = 'number';
            box.className = 'pg-number';
            box.setAttribute('aria-label', name + ' ' + labels[i]);
            const label = element('label','pg-pair',labels[i]);
            label.append(box);
            cell.append(label);
            box.onkeydown = e => { if (e.key === 'Enter') box.blur(); };
            box.onchange = () => {
                const pair = parts(values[name]);
                const n = box.valueAsNumber;
                if (Number.isFinite(n)) pair[i] = Math.max(Number(box.min), Math.min(Number(box.max), n));
                set(pair.join(','));
            };
        });
        return () => {
            const pair = parts(values[name]);
            boxes.forEach((box, i) => {
                box.min = range ? (i ? pair[0] : values.min) : 1;
                box.max = range ? (i ? values.max : pair[1]) : (i ? 180 : 320);
                box.step = range ? values.step : 1;
                box.value = pair[i];
            });
        };
    } else if (kind === 'number') {
        input.type = 'range';
        const box = element('input', 'pg-number');
        box.type = 'number';
        box.setAttribute('aria-label', name + ' を数値で指定');
        input.oninput = () => set(input.value);
        box.onchange = () => {
            const {min,max} = limits(field,values);
            const n = box.valueAsNumber;
            set(Number.isFinite(n) ? String(Math.min(max, Math.max(min, field.Type === 'int' ? Math.round(n) : n))) : values[name]);
        };
        box.onkeydown = e => { if (e.key === 'Enter') box.blur(); };
        cell.append(box);
        if (nullable) {
            const auto = button('自動');
            auto.setAttribute('aria-label', name + ' を自動にする');
            auto.onclick = () => set(null);
            cell.append(auto);
        }
        refresh = v => {
            const bounds = limits(field,values);
            Object.assign(input,bounds);
            Object.assign(box, {...bounds,step:'any',value:v ?? '',placeholder:'自動'});
            input.value = v ?? bounds.min;
            cell.querySelector('button')?.setAttribute('aria-pressed',String(v === null));
        };
    } else if (kind === 'text' || kind === 'strings') {
        input.type = 'text';
        input.autocomplete = 'off';
        input.maxLength = name === 'label' ? 10 : 64;
        input.placeholder = nullable ? 'null' : '';
        const nonempty = field.Required || name === 'title' || (name === 'key' && field.Explicit);
        if (kind === 'strings') input.placeholder = '展開するキーをカンマ区切りで入力';
        const commit = () => {
            if (nonempty && !input.value.trim()) return;
            set(nullable && input.value.trim() === '' ? null : input.value);
        };
        input.onblur = () => {
            if (nonempty) input.value = values[name];
            if (kind === 'strings') set(keys(input.value).join(','));
        };
        input.oninput = event => { if (!event.isComposing) commit(); };
        input.oncompositionend = commit;
        if (name === 'label') {
            const options = element('datalist');
            options.id = 'pg-labels';
            for (const label of presets) options.append(new Option(label,label));
            input.setAttribute('list', options.id);
            input.title = '最大10文字。一部の漢字・絵文字は非対応です。';
            cell.append(options);
        }
    } else if (kind === 'color') {
        input.type = 'color';
        const value = element('span','pg-hex');
        const colors = element('div', 'pg-colors');
        for (const [title, ...rgb] of palette) {
            const swatch = button('');
            swatch.title = title;
            swatch.setAttribute('aria-label', name + ' ' + title);
            swatch.style.setProperty('--chip',hex(rgb.join(',')));
            swatch.onclick = () => set([...rgb,parts(values[name])[3]].join(','));
            colors.append(swatch);
        }
        input.oninput = () => set([...input.value.match(/\w\w/g).map(c => Number((parseInt(c,16)/255).toFixed(4))),parts(values[name])[3]].join(','));
        cell.append(value,colors);
        refresh = v => {
            input.value = value.textContent = hex(v);
            for (const chip of colors.children) chip.setAttribute('aria-pressed',String(chip.style.getPropertyValue('--chip') === input.value));
        };
    }
    cell.prepend(input);
    return () => {
        const v = values[name];
        if (!['range','checkbox','color'].includes(input.type) && (input.type !== 'text' || document.activeElement !== input)) {
            input.value = v ?? (input.tagName === 'SELECT' ? 'null' : '');
        }
        refresh(v);
    };
}

function createControls(panel, bar, story, values, update) {
    const count = element('strong','pg-count');
    const search = Object.assign(element('input','pg-filter'),{type:'search',placeholder:'引数を検索'});
    search.setAttribute('aria-label','引数を検索');
    const changed = button('変更のみ','funnel');
    changed.setAttribute('aria-pressed','false');
    bar.prepend(count,search,changed);
    const rows = [];
    const groups = new Map();
    const header = element('div','pg-columns');
    for (const label of ['引数 / 型','API 既定値','コントロール']) header.append(element('span','',label));
    panel.append(header);
    function change(key,next) {
        const previous = values[key];
        values[key] = next;
        normalize(values,key,previous);
        update();
    }
    const group = field => readOnly(field) ? 4 : field.Owner === 'Story' ? 1 :
        field.Owner !== 'Widget' ? 0 : ['width','height','isEnabled'].includes(field.Name) ? 2 : 3;
    const labels = [story.Name, '見本のコンテンツ', 'Widget · 基本', 'Widget · その他', 'イベント・参照専用'];
    const sorted = [...story.Fields].sort((a,b) => group(a)-group(b) || Number(b.Explicit)-Number(a.Explicit));
    for (const field of sorted) {
        const index = group(field);
        if (!groups.has(index)) {
            const section = element('details','pg-group');
            section.open = index < 3;
            section.append(element('summary','',labels[index]));
            groups.set(index,section);
            panel.append(section);
        }
        const name = field.Name;
        const row = element('div','pg-row');
        row.dataset.name = name;
        const label = element('label','pg-label',name);
        if (!readOnly(field)) label.htmlFor = 'pg-' + name;
        label.append(element('span','pg-prop',field.Type));
        const api = element('span','pg-default',field.Required ? '必須' : field.Owner === 'Story' || readOnly(field) ? '—'
            : field.Kind === 'color' ? hex(field.Default) : field.Default === '' ? '""' : field.Default ?? 'null');
        api.title = 'API 既定値: ' + api.textContent;
        const cell = element('div','pg-editor');
        const undo = button('', 'arrow-counterclockwise');
        undo.title = name + ' を見本の初期値に戻す';
        undo.setAttribute('aria-label', undo.title);
        undo.onclick = () => change(name,field.Initial);
        const refresh = readOnly(field) ? () => {} : editor(field,cell,values,change);
        if (readOnly(field)) cell.textContent = field.Kind === 'event' ? 'コールバック' : 'コードで指定';
        row.append(label,api,cell,undo);
        groups.get(index).append(row);
        rows.push({field,row,undo,refresh,terms:[name,field.Type,field.Owner,hints[name]].join(' ').toLowerCase()});
    }
    const empty = element('p','pg-empty','一致する引数がありません。');
    panel.append(empty);
    function sync() {
        const query = search.value.trim().toLowerCase();
        const onlyChanged = changed.getAttribute('aria-pressed') === 'true';
        let shown=0;
        for (const {field,row,undo,refresh,terms} of rows) {
            const edited = values[field.Name] !== field.Initial && !readOnly(field);
            row.hidden = !terms.includes(query) || (onlyChanged && !edited);
            row.classList.toggle('pg-edited',edited);
            undo.disabled = !edited;
            refresh();
            if (field.Name.includes('.')) {
                const disabled = values[field.Name.split('.')[0]] == null;
                row.querySelector('.pg-editor').inert = disabled;
                row.setAttribute('aria-disabled', String(disabled));
                undo.disabled ||= disabled;
            }
            if (!row.hidden) shown++;
        }
        for (const section of groups.values()) {
            section.hidden = !section.querySelector('.pg-row:not([hidden])');
            if (query || onlyChanged) section.open = true;
        }
        empty.hidden = shown > 0;
        empty.textContent = onlyChanged && !query ? '見本の初期値から変更した引数はありません。' : '一致する引数がありません。';
        count.textContent = 'Controls ' + rows.filter(r => !readOnly(r.field)).length;
    }
    search.oninput = sync;
    changed.onclick = () => { changed.setAttribute('aria-pressed',String(changed.getAttribute('aria-pressed') !== 'true')); sync(); };
    return sync;
}

export async function mount(heading) {
    const kind = new URL('.', location.href).pathname.split('/').at(-2);
    const jump = element('a', 'pg-jump');
    jump.href = '#playground';
    jump.setAttribute('aria-label', 'Playground でプロパティを試す');
    jump.append(element('i', 'bi bi-sliders'), element('span', '', 'Playground'));
    document.querySelector('article h1').before(jump);
    const caption = heading.nextElementSibling;
    caption.classList.add('swatch-caption');
    const root = element('section', 'playground');
    root.setAttribute('aria-labelledby', heading.id);
    caption.after(root);
    let story;
    try {
        const response = await fetch('./controls.json');
        if (response.ok) story = await response.json();
        if (!story?.Fields) {
            // A local dotnet-only build has no capture pass. Avoid booting .NET just
            // to populate the table while the reader is browsing static samples.
            const open = button('Controls を開く', 'sliders');
            root.append(open);
            await new Promise(resolve => { open.onclick = resolve; });
            open.textContent = '読み込み中…';
            story = (await globalThis.lumytePreviewRuntime()).controls(kind);
            open.remove();
        }
    } catch {
        root.textContent = 'Controls を読み込めませんでした。ページを再読み込みしてください。';
        return;
    }
    const area = element('div', 'pg-area');
    const stage = element('div', 'pg-stage');
    stage.setAttribute('role', 'group');
    stage.setAttribute('aria-label', 'プレビュー');
    const canvas = element('canvas');
    const scale = Math.min(2, Math.max(1, Math.round(devicePixelRatio)));
    canvas.width = 320 * scale;
    canvas.height = 180 * scale;
    canvas.hidden = true;
    canvas.setAttribute('aria-label', '編集した部品のプレビュー');
    canvas.tabIndex = 0;
    const start = element('button', 'pg-start', 'プレビューを開始');
    start.type = 'button';
    start.setAttribute('aria-label', 'WebGPU プレビューを開始');
    const events = element('output', 'pg-events');
    events.setAttribute('aria-live', 'polite');
    const instructions = element('p', 'pg-instructions');
    const resetView = button('表示範囲を戻す', 'arrow-counterclockwise');
    resetView.hidden = !story.Fields.some(f => f.Name === 'onViewportChanged');
    const status = element('output', 'pg-status');
    status.setAttribute('aria-live', 'polite');
    stage.classList.toggle('pg-dark', !story.Light);
    stage.append(start, canvas, status);
    const panel = element('div', 'pg-panel');
    const bar = element('div', 'pg-bar');
    const reset = button('リセット', 'arrow-counterclockwise');
    const seeCode = button('コード', 'code-slash');
    seeCode.setAttribute('aria-expanded','false');
    seeCode.setAttribute('aria-controls','pg-code');
    bar.append(seeCode, reset);
    area.append(stage, instructions, events);
    bar.append(resetView);
    const source = element('div', 'pg-source');
    const toolbar = element('div', 'pg-toolbar');
    const short = button('部品のみ');
    const complete = button('プレビュー全体');
    const copy = button('コピー', 'copy');
    copy.setAttribute('aria-live', 'polite');
    const pre = element('pre');
    const code = element('code');
    toolbar.append(element('strong', '', 'C#'), short, complete, copy);
    pre.append(code);
    source.append(toolbar, pre);
    source.id = 'pg-code';
    source.hidden = true;
    seeCode.onclick = () => {
        source.hidden = !source.hidden;
        seeCode.setAttribute('aria-expanded', String(!source.hidden));
    };
    root.append(area, bar, source, panel);
    const initial = Object.fromEntries(story.Fields.filter(f => !readOnly(f)).map(f => [f.Name, f.Initial]));
    const values = { ...initial };
    const sync = createControls(panel, bar, story, values, update);
    let full = false;
    function showCode() {
        short.setAttribute('aria-pressed', String(!full));
        complete.setAttribute('aria-pressed', String(full));
        const source = snippet(story, values, full);
        if (source !== code.textContent) showSnippet(code, source);
        canvas.setAttribute('aria-disabled', String(values.isEnabled === 'false' || values.hitTestVisible === 'false'));
    }
    short.onclick = () => { full = false; showCode(); };
    complete.onclick = () => { full = true; showCode(); };
    let copied;
    copy.onclick = async () => {
        try {
            await navigator.clipboard.writeText(code.textContent);
            copy.textContent = 'コピー済み';
            clearTimeout(copied);
            copied = setTimeout(() => copy.replaceChildren(element('i', 'bi bi-copy'), 'コピー'), 1800);
        } catch {
            window.getSelection().selectAllChildren(code);
            status.textContent = 'コードを選択しました。手動でコピーしてください。';
        }
    };

    if (story.Poster?.startsWith('data:image/png;base64,')) {
        const poster = element('img', 'example-poster');
        poster.alt = story.Name + ' の初期表示';
        poster.src = story.Poster;
        start.replaceChildren(poster);
    }
    const unsupported = 'WebGPU 非対応のため、コードのみ更新します。';
    if (!navigator.gpu) {
        start.disabled = true;
        if (!start.querySelector('img')) start.textContent = '';
        status.textContent = unsupported;
    }
    sync();
    showCode();
    reset.classList.add('pg-reset');
    reset.onclick = () => { Object.assign(values, initial); update(); gestures.push({kind:'reset'}); draw(); };
    resetView.onclick = () => { cancelContacts(); gestures.push({kind:'reset'}); draw(); };

    // Keep one session alive while editing. Coalesce changes during startup or
    // GPU work, but never apply a click to a configuration that hasn't rendered.
    let session, busy = false, dirty = true, disposed = false;
    const gestures = [];
    let acceptsInput = false;
    const contacts = new Map();
    function update() {
        sync();
        showCode();
        dirty = true;
        gestures.length = 0;
        if (acceptsInput) { contacts.clear(); gestures.push({kind:'blur'}); }
        draw();
    }
    async function draw() {
        if (!navigator.gpu || busy || disposed) return;
        busy = true;
        stage.setAttribute('aria-busy', 'true');
        try {
            if (!session) {
                status.textContent = 'プレビューを準備しています…';
                const runtime = await globalThis.lumytePreviewRuntime();
                const context = canvas.getContext('webgpu');
                if (!context) throw new Error('WebGPU');
                session = await runtime.drawing('playground:' + kind, context);
            }
            while (!disposed && (dirty || gestures.length)) {
                const json = dirty ? JSON.stringify(values) : '';
                const gesture = dirty ? null : gestures.shift();
                dirty = false;
                const state = JSON.parse(gesture && !Array.isArray(gesture)
                    ? await session.interact(JSON.stringify(gesture), canvas.width, canvas.height)
                    : await session.play(json, ...(gesture ?? [-1, -1]), canvas.width, canvas.height));
                if (dirty || disposed) continue;
                for (const key of Object.keys(initial)) values[key] = state[key];
                // Use the same tick rounding after pointer input as in the numeric editor.
                if (!json && values.step != null && values.value != null) normalize(values, 'value', values.value);
                acceptsInput = state._acceptsInput === 'true';
                const navigation = story.Fields.some(f => f.Name === 'onViewportChanged') && values.navigation != null
                    && (values['navigation.panAxes'] !== 'None' || values['navigation.zoomAxes'] !== 'None');
                canvas.style.touchAction = navigation || ('step' in values && 'value' in values) ? 'none' : 'auto';
                instructions.textContent = navigation ? 'ドラッグで移動・ホイールで拡縮・1本指で移動・2本指でpinch。軸設定に従って操作します。' : '';
                events.textContent = story.Fields.filter(f => f.Kind === 'event' && state[f.Name] != null)
                    .map(f => f.Name + ': ' + state[f.Name]).join(' / ');
                sync();
                showCode();
                start.hidden = true;
                canvas.hidden = false;
                status.textContent = '';
            }
        } catch (error) {
            console.error(error);
            dirty = true;
            gestures.length = 0;
            canvas.hidden = true;
            start.hidden = false;
            status.textContent = '描画できませんでした。プレビューを押すと再試行します。';
            await close();
        } finally {
            busy = false;
            stage.removeAttribute('aria-busy');
            if (disposed) await close();
        }
    }
    async function close() {
        const current = session;
        session = undefined;
        await current?.stop();
    }
    function activate(event) {
        const rect = event.currentTarget.getBoundingClientRect();
        const point = event.detail === 0 && event.type === 'click' ? [160, 90] :
            [(event.clientX - rect.left) * 320 / rect.width, (event.clientY - rect.top) * 180 / rect.height];
        if ('step' in values && 'value' in values) gestures.length = 0;
        gestures.push(point);
        draw();
    }
    start.onclick = event => start.querySelector('img') ? activate(event) : draw();
    canvas.onclick = event => { if (!acceptsInput || !event.isTrusted || event.detail === 0) activate(event); };
    function coordinates(event) {
        const rect = canvas.getBoundingClientRect();
        return {x:(event.clientX - rect.left) * 320 / rect.width, y:(event.clientY - rect.top) * 180 / rect.height};
    }
    function queue(gesture) {
        const previous = gestures.at(-1);
        // Never merge across contacts, Down/Up/Cancel, settings or key transitions.
        if (gesture.kind === 'pointer' && gesture.phase === 'Move'
            && previous?.kind === 'pointer' && previous.phase === 'Move' && previous.id === gesture.id) {
            gestures[gestures.length - 1] = gesture;
        } else {
            gestures.push(gesture);
        }
        draw();
    }
    function cancelContacts() {
        if (!contacts.size) return;
        contacts.clear();
        gestures.push({kind:'blur'});
    }
    function pointer(event, phase) {
        if (!acceptsInput) {
            if ('step' in values && 'value' in values) {
                if (phase === 'Down') { canvas.setPointerCapture(event.pointerId); activate(event); }
                else if (phase === 'Move' && canvas.hasPointerCapture(event.pointerId)) activate(event);
            }
            return;
        }
        if (phase === 'Down') {
            if (event.button !== 0) return;
            canvas.focus({preventScroll:true});
            canvas.setPointerCapture(event.pointerId);
            contacts.set(event.pointerId, event.pointerType);
        }
        if (phase === 'Cancel' && !contacts.has(event.pointerId)) return;
        if (phase === 'Up' || phase === 'Cancel') contacts.delete(event.pointerId);
        queue({kind:'pointer', phase, id:event.pointerId,
            device: event.pointerType === 'touch' ? 'Touch' : event.pointerType === 'pen' ? 'Pen' : 'Mouse', ...coordinates(event)});
    }
    canvas.onpointerdown = event => pointer(event, 'Down');
    canvas.onpointermove = event => pointer(event, 'Move');
    canvas.onpointerup = event => pointer(event, 'Up');
    canvas.onpointercancel = event => pointer(event, 'Cancel');
    canvas.onlostpointercapture = event => pointer(event, 'Cancel');
    canvas.onpointerleave = event => { if (!contacts.has(event.pointerId)) pointer(event, 'Move'); };
    canvas.addEventListener('wheel', event => {
        if (!acceptsInput) return;
        if (values.navigation != null && values['navigation.zoomAxes'] !== 'None') event.preventDefault();
        const factor = event.deltaMode === 1 ? 16 : event.deltaMode === 2 ? 180 : 1;
        queue({kind:'wheel', ...coordinates(event), dx:event.deltaX * factor, dy:event.deltaY * factor});
    }, {passive:false});
    const keyNames = new Set(['ArrowLeft','ArrowRight','ArrowUp','ArrowDown','Home','End','Escape','Enter','Space']);
    for (const type of ['keydown','keyup']) canvas.addEventListener(type, event => {
        const key = event.code;
        if (!acceptsInput || !keyNames.has(key)) return;
        event.preventDefault();
        queue({kind:'key', key, down:type === 'keydown', repeat:event.repeat,
            modifiers:(event.shiftKey ? 1 : 0) | (event.ctrlKey ? 2 : 0) | (event.altKey ? 4 : 0) | (event.metaKey ? 8 : 0)});
    });
    canvas.onfocus = () => {
        if (!acceptsInput) return;
        queue({kind:'key', key:'Tab', down:true, repeat:false, modifiers:0});
        queue({kind:'key', key:'Tab', down:false, repeat:false, modifiers:0});
    };
    canvas.onblur = () => { if (acceptsInput) { contacts.clear(); queue({kind:'blur'}); } };
    window.addEventListener('blur', () => canvas.onblur());
    window.addEventListener('pagehide', event => {
        if (event.persisted) return;
        disposed = true;
        if (!busy) close();
    });
}

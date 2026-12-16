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
const defaults = {
    button: { label: '保存', width: 86, height: 38, padding: 0, hasIcon: false },
    switch: { isOn: true, markSize: 40 },
    'check-box': { isChecked: 'true', threeState: false, markSize: 22 },
    slider: { value: 0.65, step: '0.01', vertical: false, isReversed: false, length: 210 },
};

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

// The snippet shows the selected appearance, not the editor's state management.
function snippet(kind, p, full) {
    const color = `new SRgba<float>(${p.Red}f, ${p.Green}f, ${p.Blue}f, 1)`;
    const enabled = p.IsEnabled ? '' : 'isEnabled: false, ';
    const quote = text => JSON.stringify(text).replace(/[\u0085\u2028\u2029]/g, c => '\\u' + c.charCodeAt(0).toString(16).padStart(4, '0'));
    const name = label => `automationName: ${quote(label)}, with: [Align.Center()]`;
    let body;
    if (kind === 'button') {
        const text = `Text(value: ${quote(p.Label)}, layoutProvider: font`;
        const align = `with: [Align.Center()${p.Padding ? `, Padding.All(${p.Padding})` : ''}]`;
        const child = p.HasIcon
            ? `Flex(orientation: UiOrientation.Horizontal, spacing: 6,\n        mainAxisAlignment: UiMainAxisAlignment.Center,\n        crossAxisAlignment: UiCrossAxisAlignment.Center,\n        ${align})[\n        Icon(source: UiPreview.PlusIcon, size: 14, with: [Align.Center()]),\n        ${text}, with: [Align.Center()])]`
            : `${text}, ${align})`;
        body = `Button(width: ${p.Width}, height: ${p.Height},\n    ${enabled}${name(p.Label)})[\n    Button.Background()[Rectangle(fill: ${color})],\n    ${child}]`;
    } else if (kind === 'slider') {
        body = `Slider(value: ${p.Value}, step: ${p.Step}, width: ${p.Width}, height: ${p.Height},
    orientation: UiOrientation.${p.Vertical ? 'Vertical' : 'Horizontal'}, isReversed: ${p.IsReversed},
    trackColor: new SRgba<float>(0.64f, 0.70f, 0.73f, 1),
    thumbColor: ${color},
    ${enabled}${name('音量')})`;
    } else {
        const toggle = kind === 'switch';
        const control = toggle ? `Switch(isOn: ${p.IsOn}` :
            `CheckBox(isChecked: ${p.IsChecked ?? '(bool?)null'}, threeState: ${p.ThreeState}`;
        body = `${control}, markSize: ${p.MarkSize}, gap: 0,
    trackColor: ${color},
    foreground: new SRgba<float>(${toggle ? '0.14f, 0.23f, 0.29f' : '0.89f, 0.96f, 0.94f'}, 1),
    ${enabled}${name(toggle ? '通知' : '確認')})`;
    }
    if (!full) return body;
    const label = kind === 'button';
    return `using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.${label ? 'Media' : 'Controls'}.Compose;

return UiPreview.${label ? 'WithText(font' : 'Show(()'} =>
    ${body.replaceAll('\n', '\n    ')});`;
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

function properties(kind, values) {
    const [, Red, Green, Blue] = kind === 'button' && !values.isEnabled
        ? ['無効', 0.44, 0.50, 0.54] : palette[values.color];
    const common = { IsEnabled: values.isEnabled, Red, Green, Blue };
    if (kind === 'button') {
        return { ...common, Label: values.label, HasIcon: values.hasIcon, Padding: values.padding,
            Width: values.width, Height: values.height };
    }
    if (kind === 'slider') {
        return { ...common, Value: values.value, Step: Number(values.step), Vertical: values.vertical,
            IsReversed: values.isReversed, Width: values.vertical ? 24 : values.length, Height: values.vertical ? values.length : 24 };
    }
    if (kind === 'switch') return { ...common, IsOn: values.isOn, MarkSize: values.markSize };
    return { ...common, IsChecked: values.isChecked === 'null' ? null : values.isChecked === 'true',
        ThreeState: values.threeState, MarkSize: values.markSize };
}

function createControls(panel, kind, values, update) {
    const fields = new Map();
    function add(key, title, prop, input, read) {
        const row = element('label', 'pg-row');
        const label = element('span', 'pg-label', title);
        label.append(element('span', 'pg-prop', prop));
        input.name = key;
        row.append(label, input);
        panel.append(row);
        fields.set(key, input);
        input.addEventListener('input', event => {
            if (event.isComposing) return;
            if (key === 'padding') {
                // Keep the usable space fixed as the insets grow.
                const extra = 2 * (input.valueAsNumber - values.padding);
                values.width += extra;
                values.height += extra;
            }
            values[key] = read(input);
            if (key === 'isChecked' && values.isChecked === 'null') values.threeState = true;
            if (key === 'threeState' && !values.threeState && values.isChecked === 'null') values.isChecked = 'false';
            if (key === 'vertical') values.length = values.vertical ? 132 : 210;
            update();
        });
    }
    function range(key, title, prop, min, max, step = 1) {
        const input = Object.assign(element('input'), { type: 'range', min, max, step });
        add(key, title, prop, input, node => node.valueAsNumber);
        const scale = element('span', 'pg-scale');
        input.replaceWith(scale);
        scale.append(input, element('span', 'pg-value'));
    }
    function toggle(key, title, prop = key) {
        add(key, title, prop, Object.assign(element('input'), { type: 'checkbox' }), node => node.checked);
    }
    function select(key, title, prop, choices) {
        const input = element('select');
        for (const [value, name] of choices) input.add(new Option(name, value));
        add(key, title, prop, input, node => node.value);
    }

    if (kind === 'button') {
        const input = Object.assign(element('input'), { type: 'text', maxLength: 10, autocomplete: 'off' });
        input.addEventListener('blur', () => { input.value = values.label; });
        const options = element('datalist');
        options.id = 'pg-labels';
        for (const label of presets) options.append(new Option(label, label));
        input.setAttribute('list', options.id);
        add('label', '文字', 'Text.value', input, node => node.value);
        const hint = element('small', 'pg-hint', '最大10文字。一部の漢字・絵文字は非対応です。');
        hint.id = 'pg-label-hint';
        input.setAttribute('aria-describedby', hint.id);
        input.addEventListener('compositionend', () => { values.label = input.value; update(); });
        panel.append(options, hint);
        range('width', '幅', 'width', 56, 272);
        range('height', '高さ', 'height', 28, 104);
        range('padding', '内側の余白', 'Padding.All', 0, 16);
        toggle('hasIcon', 'アイコン', 'Icon');
    } else if (kind === 'slider') {
        range('value', '値', 'value', 0, 1, 0.01);
        select('step', '刻み幅', 'step', ['0.01', '0.05', '0.1', '0.25', '0.5'].map(n => [n, n]));
        range('length', '長さ', 'width', 64, 280);
        toggle('vertical', '縦向き', 'orientation');
        toggle('isReversed', '反転');
    } else {
        if (kind === 'switch') toggle('isOn', 'オン');
        else {
            select('isChecked', '選択状態', 'isChecked', [['false', '未選択'], ['true', '選択'], ['null', '一部']]);
            toggle('threeState', '3状態');
        }
        range('markSize', '大きさ', 'markSize', 14, kind === 'switch' ? 88 : 64);
    }
    const colors = element('div', 'pg-row');
    const colorLabel = element('span', 'pg-label', '色');
    colorLabel.id = 'pg-color-title';
    colorLabel.append(element('span', 'pg-prop', kind === 'button' ? 'fill' : kind === 'slider' ? 'thumbColor' : 'trackColor'));
    const paletteRow = element('div', 'pg-colors');
    paletteRow.setAttribute('role', 'radiogroup');
    paletteRow.setAttribute('aria-labelledby', colorLabel.id);
    palette.forEach(([title, ...rgb], i) => {
        const radio = Object.assign(element('input'), { type: 'radio', name: 'color', title, value: i });
        radio.setAttribute('aria-label', title);
        radio.style.setProperty('--chip', 'rgb(' + rgb.map(c => Math.round(c * 255)).join(' ') + ')');
        radio.addEventListener('change', () => { values.color = i; update(); });
        paletteRow.append(radio);
    });
    colors.append(colorLabel, paletteRow);
    panel.append(colors);
    toggle('isEnabled', '有効');

    return () => {
        if (kind === 'button') {
            const minimum = Math.max(56, [...values.label].length * 16 + (values.hasIcon ? 32 : 12)) + 2 * values.padding;
            fields.get('width').min = minimum;
            fields.get('height').min = 28 + 2 * values.padding;
            values.width = Math.min(272, Math.max(minimum, values.width));
            values.height = Math.min(104, Math.max(28 + 2 * values.padding, values.height));
        } else if (kind === 'slider') {
            fields.get('length').max = values.vertical ? 156 : 280;
            fields.get('length').closest('label').querySelector('.pg-prop').textContent = values.vertical ? 'height' : 'width';
            fields.get('value').step = values.step;
            values.value = Number((Math.round(values.value / values.step) * values.step).toFixed(2));
        }
        for (const [key, input] of fields) {
            if (input.type === 'checkbox') input.checked = values[key];
            else if (input.value !== String(values[key]) && !input.matches('input[type=text]:focus')) input.value = values[key];
            if (input.type === 'range') input.nextElementSibling.textContent = input.value;
        }
        for (const radio of paletteRow.children) {
            radio.checked = values.color === Number(radio.value);
            radio.disabled = kind === 'button' && !values.isEnabled;
        }
    };
}

export function mount(heading, posters) {
    const kind = location.pathname.split('/')[4];
    if (!Object.hasOwn(defaults, kind)) return;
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
    const start = element('button', 'pg-start', 'プレビューを開始');
    start.type = 'button';
    start.setAttribute('aria-label', 'WebGPU プレビューを開始');
    const status = element('output', 'pg-status');
    status.setAttribute('aria-live', 'polite');
    stage.append(start, canvas, status);
    const panel = element('div', 'pg-panel');
    const bar = element('div', 'pg-bar');
    const reset = button('リセット', 'arrow-counterclockwise');
    bar.append(element('strong', '', 'プロパティ'), reset);
    panel.append(bar);
    area.append(stage, panel);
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
    root.append(area, source);

    const initial = { ...defaults[kind], isEnabled: true, color: 0 };
    const values = { ...initial };
    const sync = createControls(panel, kind, values, update);
    let full = false;
    function showCode() {
        short.setAttribute('aria-pressed', String(!full));
        complete.setAttribute('aria-pressed', String(full));
        const source = snippet(kind, properties(kind, values), full);
        if (source !== code.textContent) showSnippet(code, source);
        canvas.setAttribute('aria-disabled', String(!values.isEnabled));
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

    posters.then(() => {
        const img = document.querySelector('#example-look-basic .example-poster');
        if (img) start.replaceChildren(img.cloneNode());
    });
    const unsupported = 'WebGPU 非対応のため、コードのみ更新します。';
    if (!navigator.gpu) {
        start.disabled = true;
        start.textContent = '';
        status.textContent = unsupported;
    }
    sync();
    showCode();
    reset.onclick = () => { Object.assign(values, initial); update(); };

    // Keep one session alive while editing. Coalesce changes during startup or
    // GPU work, but never apply a click to a configuration that hasn't rendered.
    let session, busy = false, dirty = true, disposed = false;
    const gestures = [];
    function update() {
        sync();
        showCode();
        dirty = true;
        gestures.length = 0;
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
                const json = dirty ? JSON.stringify(properties(kind, values)) : '';
                const [x, y] = dirty ? [-1, -1] : gestures.shift();
                dirty = false;
                const state = JSON.parse(await session.play(json, x, y, canvas.width, canvas.height));
                if (dirty || disposed) continue;
                if (kind === 'switch') values.isOn = state.IsOn;
                if (kind === 'check-box') values.isChecked = String(state.IsChecked);
                if (kind === 'slider') values.value = state.Value;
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
        if (kind === 'slider') gestures.length = 0;
        gestures.push(point);
        draw();
    }
    start.onclick = event => start.querySelector('img') ? activate(event) : draw();
    canvas.onclick = activate;
    if (kind === 'slider') {
        canvas.style.touchAction = 'none';
        canvas.onpointerdown = event => {
            if (event.button !== 0) return;
            canvas.setPointerCapture(event.pointerId);
            activate(event);
        };
        canvas.onpointermove = event => { if (canvas.hasPointerCapture(event.pointerId)) activate(event); };
    }
    window.addEventListener('pagehide', event => {
        if (event.persisted) return;
        disposed = true;
        if (!busy) close();
    });
}

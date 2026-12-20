import { snippet, parts, keys, readOnly } from './playground-values.js';
import { bindPreviewInput } from './playground-input.js';
import { applyPreviewState } from './playground-lifecycle.js';

// Loaded only on component and drawing pages with a Playground heading.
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
    iconScale:'アイコンの倍率', roadWidth:'道路の幅', outline:'道路の縁', water:'水域', building:'建物',
    longitude:'経度', latitude:'緯度', mapZoom:'ズーム',
    cornerRadius:'角の半径', endX:'終点 X', endY:'終点 Y', union:'和集合',
    spriteSize:'表示サイズ', secondFrame:'右の絵', maskLevel:'中央の濃度', fieldSize:'拡大後の幅',
    tipX:'頂点 X', tipCoverage:'頂点の被覆率', fadeLeft:'左を薄く', iconGap:'中心の間隔', stagger:'上下にずらす',
    sunY:'太陽の高さ', deferCloud:'雲を保留', message:'文字列', fontSize:'文字サイズ', textColor:'文字色',
    latinFirst:'欧文を優先', mixedSize:'文字サイズ', alignment:'行揃え', boxWidth:'段落の幅', wrapWidth:'折り返し幅',
    letterSpacing:'字間', lineHeight:'行の高さの倍率', useInk:'輪郭を囲む', spaces:'先頭の空白',
    direction:'段落の方向', accentSize:'強調サイズ', accent:'強調色', decoration:'装飾', haloWidth:'縁の幅', haloColor:'縁の色',
    caretIndex:'キャレット位置', highlight:'選択を表示', magnify:'倍率', ligatures:'合字', kerning:'字詰め',
    gradient:'グラデーション',
    lineWidth:'線の太さ', cap:'線端', join:'接合', ink:'線の色', radius:'半径', warm:'暖色', rule:'塗り規則',
    reverse:'内側を反転', holeSize:'穴の半幅', controlX:'制御点 X', controlY:'制御点 Y', guides:'補助線',
    midpoint:'中間色の位置', opacity:'不透明度', extend:'端の外', radial:'放射状', degrees:'回転角度',
    zoom:'拡大率', mirror:'左右反転', clipWidth:'クリップ幅', diamond:'ひし形', offsetX:'横移動', mode:'合成方法', swap:'前後交換',
    selectedKey:'選択キー', expandedKeys:'展開', indentation:'字下げ', headerHeight:'見出しの高さ', headerWidth:'見出しの幅',
    isOpen:'開閉', title:'タイトル', isModal:'モーダル', text:'文字', isReadOnly:'読み取り専用', placement:'位置',
    strokeWidth:'線の太さ', popupSize:'ポップアップの大きさ', initialClientSize:'初期サイズ', anchor:'起点',
    width:'幅', height:'高さ', markSize:'大きさ', gap:'間隔', trackColor:'トラック', foreground:'前景色', background:'背景色',
    accentColor:'アクセント色', thumbColor:'つまみ', fill:'塗り', isOn:'オン', isChecked:'選択状態', threeState:'3状態', isExpanded:'展開',
    orientation:'方向', spacing:'間隔', min:'最小値', max:'最大値', step:'刻み幅', value:'値', isReversed:'反転',
    label:'文字', hasIcon:'アイコン', padding:'内側の余白', isEnabled:'有効', isVisible:'表示', focusable:'フォーカス',
    automationName:'読み上げ名', clipToBounds:'切り抜き', hitTestVisible:'入力判定', isPresent:'配置', color:'色',
};
const hex = text => '#' + parts(text).slice(0, 3).map(n => Math.round(n * 255).toString(16).padStart(2, '0')).join('');

function limits(field, values) {
    const bounds = {
        cornerRadius:[0,48], endX:[64,292], endY:[28,152], spriteSize:[48,144,6],
        fieldSize:[32,176], maskLevel:[0,255], tipX:[68,252], tipCoverage:[0,1,0.05], iconGap:[50,80], sunY:[-28,28],
        fontSize:[12,54], mixedSize:[14,36], boxWidth:[170,280], wrapWidth:[120,288], letterSpacing:[-2,12,0.5],
        lineHeight:[0.8,2.2,0.05], spaces:[0,6], accentSize:[18,54], haloWidth:[0,12,0.5], caretIndex:[0,7],
        magnify:[0.5,2.5,0.1],
        lineWidth:[2,36], radius:[8,52], holeSize:[6,48], controlX:[24,296], controlY:[8,172],
        iconScale:[0.5,3.5,0.1], roadWidth:[1,32], longitude:[-180,180,0.01], latitude:[-85.06,85.06,0.01], mapZoom:[0,2,0.05],
        midpoint:[0.05,0.95,0.05], opacity:[0,1,0.05], degrees:[-180,180], zoom:[0.5,1.5,0.05],
        clipWidth:[12,248], offsetX:[-100,100],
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
    input.setAttribute('aria-label', field.Owner === 'Drawing' && hints[name] ? hints[name] + ' ' + name : name);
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
    const drawing = story.Fields.some(field => field.Owner === 'Drawing');
    const defaults = drawing ? '初期値' : 'API 既定値';
    for (const label of [drawing ? '変数 / 型' : '引数 / 型', defaults, 'コントロール']) header.append(element('span','',label));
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
        const label = element('label','pg-label',drawing ? hints[name] || name : name);
        if (!readOnly(field)) label.htmlFor = 'pg-' + name;
        label.append(element('span','pg-prop',drawing ? name + ' : ' + field.Type : field.Type));
        const initial = drawing ? field.Initial : field.Default;
        const api = element('span','pg-default',field.Required ? '必須' : field.Owner === 'Story' || readOnly(field) ? '—'
            : field.Kind === 'color' ? hex(initial) : initial === '' ? '""' : initial ?? 'null');
        api.title = defaults + ': ' + api.textContent;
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
    const path = new URL('.', location.href).pathname;
    const fallback = document.querySelector('article .drawing-story, article .component-story');
    const drawing = Boolean(fallback?.classList.contains('drawing-story'));
    const kind = (drawing ? 'drawing2d/' : '') + path.split('/').at(-2);
    const jump = element('a', 'pg-jump');
    jump.href = '#playground';
    jump.setAttribute('aria-label', 'Playground でプロパティを試す');
    jump.append(element('i', 'bi bi-sliders'), element('span', '', 'Playground'));
    document.querySelector('article h1').before(jump);
    const caption = heading.nextElementSibling;
    caption.classList.add('swatch-caption');
    const root = element('section', 'playground');
    root.setAttribute('aria-labelledby', heading.id);
    if (fallback) fallback.prepend(root);
    else caption.after(root);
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
    canvas.setAttribute('aria-label', drawing ? '編集した描画のプレビュー' : '編集した部品のプレビュー');
    const start = element('button', 'pg-start', 'プレビューを開始');
    start.type = 'button';
    const startLabel = element('span', 'pg-start-label');
    const live = element('span', 'pg-live', '操作中');
    live.hidden = true;
    start.setAttribute('aria-label', story.Vector ? 'プレビューを開始' : 'WebGPU プレビューを開始');
    const events = element('output', 'pg-events');
    events.setAttribute('aria-live', 'polite');
    const instructions = element('p', 'pg-instructions');
    const resetView = button('表示範囲を戻す', 'arrow-counterclockwise');
    resetView.hidden = !story.Fields.some(f => f.Name === 'onViewportChanged');
    const status = element('output', 'pg-status');
    status.setAttribute('aria-live', 'polite');
    stage.classList.toggle('pg-dark', !story.Light);
    stage.append(start, canvas, live, status);
    const previewUi = {stage, start, canvas, status, label:startLabel, live};
    applyPreviewState(previewUi, 'idle');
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
    const short = button(drawing ? '描画のみ' : '部品のみ');
    const complete = button('プレビュー全体');
    const copy = button('コピー', 'copy');
    copy.setAttribute('aria-live', 'polite');
    const pre = element('pre');
    // This snippet has its own token styling. Do not re-highlight its spans in DocFX.
    const code = element('code', 'nohighlight');
    toolbar.append(element('strong', '', 'C#'), short, complete, copy);
    pre.append(code);
    source.append(toolbar, pre);
    source.id = 'pg-code';
    source.hidden = true;
    seeCode.onclick = () => {
        source.hidden = !source.hidden;
        seeCode.setAttribute('aria-expanded', String(!source.hidden));
    };
    // Keep the static C# accessible until the editor is ready, also without JS.
    fallback?.querySelector(':scope > pre')?.remove();
    if (drawing) {
        root.classList.add('pg-drawing');
        source.hidden = false;
        seeCode.setAttribute('aria-expanded','true');
        let context = '';
        if (story.Source.includes('new ParleyTextEngine2D(')) {
            const families = story.Source.includes('var japanese =') ? 'family と japanese' : 'family';
            context = '記録中の canvas、文字エンジン engine、登録済みのフォント名 ' + families + ' を使います。';
        } else if (kind === 'drawing2d/map-view') {
            context = '記録中の canvas、MapSession map、MapView を置いた UiSurface surface を使います。';
        } else if (kind === 'drawing2d/map') {
            context = '記録中の canvas と、タイルを読み込んだ MapSession map を使います。';
        } else if (story.Source.includes('new PreviewTexture2D(')) {
            context = '記録中の canvas と転送済みの texture を使います。';
        } else if (story.Source.includes('new DrawingPacketStore2D(')) {
            context = '記録中の canvas、登録先の store、太陽の描画 ID sun を使います。';
        }
        if (context) toolbar.after(element('p', 'pg-context', context + '準備手順は「プレビュー全体」で確認できます。'));
        root.append(area, bar, panel, source);
    } else {
        root.append(area, bar, source, panel);
    }
    const initial = Object.fromEntries(story.Fields.filter(f => !readOnly(f)).map(f => [f.Name, f.Initial]));
    const values = { ...initial };
    const sync = createControls(panel, bar, story, values, update);
    let full = false;
    function showCode() {
        short.setAttribute('aria-pressed', String(!full));
        complete.setAttribute('aria-pressed', String(full));
        const note = toolbar.nextElementSibling;
        if (note?.classList.contains('pg-context')) note.hidden = full;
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
        start.replaceChildren(poster, startLabel);
    }
    if (!start.querySelector('img')) start.replaceChildren(startLabel);
    function useCodeOnly() {
        applyPreviewState(previewUi, 'unsupported');
    }
    if (!story.Vector && !navigator.gpu) useCodeOnly();
    sync();
    showCode();
    reset.classList.add('pg-reset');
    reset.onclick = () => { Object.assign(values, initial); update(); gestures.push({kind:'reset'}); draw(); };
    resetView.onclick = () => { input.cancel(); gestures.push({kind:'reset'}); draw(); };

    // Keep one session alive while editing. Coalesce changes during startup or
    // GPU work, but never apply a click to a configuration that hasn't rendered.
    let session, busy = false, dirty = true, disposed = false;
    const gestures = [];
    const input = bindPreviewInput(canvas, values, queue, activate);
    function queue(gesture) {
        const previous = gestures.at(-1);
        if (gesture.kind === 'pointer' && gesture.phase === 'Move'
            && previous?.kind === 'pointer' && previous.phase === 'Move' && previous.id === gesture.id) {
            gestures[gestures.length - 1] = gesture;
        } else {
            gestures.push(gesture);
        }
        draw();
    }
    function update() {
        sync();
        showCode();
        dirty = true;
        gestures.length = 0;
        input.cancel();
        draw();
    }
    async function draw() {
        if (start.disabled || busy || disposed) return;
        busy = true;
        stage.setAttribute('aria-busy', 'true');
        try {
            if (!session) {
                applyPreviewState(previewUi, 'starting');
                // Some browsers expose navigator.gpu without a usable adapter.
                // Probe on first interaction, before downloading the Wasm runtime.
                if (!story.Vector && !await navigator.gpu.requestAdapter()) return useCodeOnly();
                if (disposed) return;
                const context = canvas.getContext(story.Vector ? '2d' : 'webgpu');
                if (!context) return useCodeOnly();
                const runtime = await globalThis.lumytePreviewRuntime();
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
                const navigation = input.update(state);
                instructions.textContent = values.mapZoom != null ? 'ドラッグで移動・ホイールまたはズーム欄で拡縮。' : navigation ? 'ドラッグで移動・ホイールで拡縮・1本指で移動・2本指でpinch。軸設定に従って操作します。' : '';
                events.textContent = story.Fields.filter(f => f.Kind === 'event' && state[f.Name] != null)
                    .map(f => f.Name + ': ' + state[f.Name]).join(' / ');
                sync();
                showCode();
                const firstFrame = canvas.hidden;
                applyPreviewState(previewUi, 'running');
                // On a cold tap, reveal the first frame before submitting the
                // gesture. Numeric edits already render without a queued click.
                if (firstFrame && gestures.length) {
                    await new Promise(resolve => requestAnimationFrame(resolve));
                }
            }
        } catch (error) {
            console.error(error);
            dirty = true;
            gestures.length = 0;
            applyPreviewState(previewUi, canvas.hidden ? 'failed-startup' : 'failed-operation', error);
            try { await close(); } catch (cleanupError) { console.error(cleanupError); }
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
    start.onclick = event => {
        event.preventDefault();
        if (busy || disposed) return;
        if (start.querySelector('img')) activate(event);
        else draw();
    };
    window.addEventListener('pagehide', event => {
        if (event.persisted) return;
        disposed = true;
        input.dispose();
        if (!busy) close();
    });
}

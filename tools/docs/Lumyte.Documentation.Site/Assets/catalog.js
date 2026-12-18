// These compact illustrations are navigation, not substitute controls. The linked
// pages render the real C# examples. Without JS the ordinary Markdown list remains.
const pictures = {
    button: ['solid', '保存'], text: ['label', '春の便り'], image: ['landscape', '☀'],
    'map-view': ['map-view', ''], icon: ['label', '★'], rectangle: ['solid', ''], separator: ['rule', ''],
    'busy-indicator': ['label', '◌ 読み込み中'], 'progress-bar': ['meter', ''],
    'line-chart': ['label', '▁▃▂▆▄▇'], 'scatter-chart': ['label', '· •  · •'],
    'chart-scale': ['layers', 'X / Y'], 'line-plot': ['label', '╱╲╱'],
    'scatter-plot': ['label', '· • ·'], 'chart-legend': ['label', '━ Samples'], switch: ['toggle', '通知'],
    'check-box': ['label', '☑ 確認済み'], 'radio-group': ['label', '◉ 標準　○ 高'],
    'radio-button': ['label', '◉ 標準'], 'toggle-button': ['solid', '★ お気に入り'],
    slider: ['track', ''], 'range-slider': ['track range', ''],
    'numeric-box': ['field', '12.5　↕'], 'text-box': ['field', '青木│'],
    'ime-candidate-view': ['field', '1　変換　2　返還'],
    stack: ['blocks vertical', ''], flex: ['blocks flex', ''], grid: ['blocks grid', ''],
    wrap: ['blocks wrap', ''], panel: ['layers', ''], 'sized-box': ['size', '80 × 32'],
    'scroll-view': ['field', '一覧　 ▥'], 'scroll-bar': ['scroll', ''],
    'items-repeater': ['label', '●  ●  ●'], 'list-box': ['field', '▪ 東京　▪ 大阪'],
    'combo-box': ['field', '東京　　 ▾'], 'tree-view': ['label', '▾ 資料\n  └ 見積書'],
    'data-grid': ['table', '商品　価格\n鉛筆　120'],
    'tab-view': ['field', '▏概要　詳細'], 'tab-item': ['solid', '概要'],
    expander: ['label', '▸ 配送の詳細'], menu: ['field', '≡　操作　▾'],
    'menu-item': ['label', '＋ 新規作成'], tooltip: ['bubble', '補足説明'],
    popup: ['field', '⋮　メニュー'], dialog: ['field', '削除しますか？\n戻る　 削除'],
    'dialog-content': ['table', '確認\n変更を保存'], toast: ['solid', '✓ 保存しました'],
    'toast-host': ['layers', '通知'], 'web-view': ['field', '◉  https://…'],
};

function enhanceCatalog() {
    if (!/\/guides\/ui\/components\/(index\.html)?$/.test(location.pathname)) return;
    const groups = [];
    for (const list of document.querySelectorAll('article h2 + ul')) {
        const heading = list.previousElementSibling;
        list.classList.add('component-grid');
        for (const item of list.children) {
            const link = item.querySelector('a');
            const slug = link.pathname.split('/').filter(p => p && p !== 'index.html').pop();
            const [style, text] = pictures[slug] || ['label', slug];
            const picture = document.createElement('span');
            picture.className = 'component-picture ' + style;
            picture.ariaHidden = 'true';
            picture.textContent = text;
            if (style.startsWith('blocks')) {
                for (let i = 0; i < 4; i++) picture.append(document.createElement('i'));
            }
            const description = document.createElement('span');
            description.className = 'component-caption';
            description.textContent = item.textContent.slice(link.textContent.length).replace(/^\s*—\s*/, '');
            link.prepend(picture);
            link.append(description);
            item.replaceChildren(link);
        }
        groups.push({list, heading});
    }
    installFilter(groups, '部品', '音量、Button');
}

function installFilter(groups, type, examples) {
    if (!groups.length) return;
    const search = document.createElement('input');
    search.type = 'search';
    search.className = 'form-control';
    search.placeholder = type + 'を探す（例：' + examples + '）';
    search.setAttribute('aria-label', type + 'を絞り込む');
    const count = document.createElement('output');
    count.className = 'component-count';
    groups[0].heading.before(search, count);
    const normalize = s => s.normalize('NFKC').toLowerCase().replace(/[ぁ-ゖ]/gu, c => String.fromCharCode(c.charCodeAt(0) + 96));
    function filter() {
        let hits = 0;
        const words = normalize(search.value).trim().split(/\s+/);
        for (const {list, heading} of groups) {
            const before = hits;
            for (const item of list.children) {
                const content = normalize(item.textContent + ' ' + (item.dataset.terms || ''));
                item.hidden = !words.every(w => content.includes(w));
                if (!item.hidden) hits++;
            }
            heading.hidden = list.hidden = before === hits;
        }
        count.textContent = hits ? (type === '部品' ? hits + ' 件の部品' : hits + ' 件') : '一致する' + type + 'がありません。別の名前や用途を入力してください。';
    }
    search.addEventListener('input', filter);
    filter();
}

if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', enhanceCatalog);
else enhanceCatalog();

// Retain the original title for indexing and no-script navigation.
const article = document.querySelector('article');
if (article && /^\/(index\.html)?$/.test(location.pathname)) {
    document.body.classList.add('docs-home');
}
if (article && /^\/guides\/ui\/components\/[^/]+\/(index\.html)?$/.test(location.pathname)) {
    article.classList.add('component-doc');
    const guide = document.createElement('a');
    guide.className = 'state-guide';
    guide.href = '/guides/ui/concepts/state/';
    guide.textContent = '状態とイベント →';
    document.querySelector('#affix')?.after(guide);
    const title = article.querySelector('h1');
    const parts = title?.textContent.trim().match(/^UI：(.+)（([^（）]+)）$/);
    if (parts) {
        const localName = document.createElement('small');
        localName.textContent = parts[1];
        title.replaceChildren(parts[2], localName);
    }
}

if (article && location.pathname.startsWith('/guides/ui/')) {
    const title = article.querySelector('h1');
    if (title?.firstChild?.nodeType === Node.TEXT_NODE) {
        title.firstChild.textContent = title.firstChild.textContent.replace(/^UI：/, '');
    }
}

// Keep old bookmarks useful without loading the removed examples or starting Wasm.
async function followMovedExample() {
    const path = /^\/guides\/(ui\/[a-z0-9/-]+)\/(?:index\.html)?$/.exec(location.pathname);
    const id = /^#example-([a-z0-9-]+)$/.exec(location.hash);
    if (!article || !path || !id || document.getElementById(id[0].slice(1))) return;
    const { replacementFor } = await import('/interactive/replaced-examples.js');
    if (location.hash !== id[0]) return;
    const replacement = replacementFor('features/' + path[1] + '.md#' + id[1]);
    if (replacement) {
        const target = new URL(replacement, location.origin);
        location.replace(target.pathname + location.search + target.hash);
        return;
    }
    if (!article.classList.contains('component-doc')) return;
    const link = article.querySelector('a[href^="/guides/ui/"][href*="#example-"]');
    if (!link || link.origin !== location.origin || link.pathname === location.pathname) return;
    location.replace(link.pathname + location.search + location.hash);
}
followMovedExample();
window.addEventListener('hashchange', followMovedExample);

// Reuse the initial C# frames. Browsing this gallery must never start WebGPU.
const motionPosters = new Set([
    'player', 'easing', 'keyframes', 'hold', 'timing', 'path', 'hermite', 'rotation',
    'sequence', 'stagger', 'reverse', 'remap', 'blend',
]);

function lessonCatalog() {
    const audio = /^\/guides\/audio\/(?:index\.html)?$/.test(location.pathname);
    if (!audio && !/^\/guides\/input\/(?:index\.html)?$/.test(location.pathname)) return;
    const groups = [];
    for (const list of document.querySelectorAll('article h2 + ul')) {
        groups.push({list, heading:list.previousElementSibling});
        list.classList.add('drawing-grid');
        for (const item of list.children) {
            const link = item.querySelector('a');
            const route = link.pathname.replace(/^\/guides\//, '').replace(/\/(index\.html)?$/, '');
            const terms = (audio ? audioTerms : inputTerms)[route] ?? [];
            item.dataset.terms = terms.join(' ');
            const caption = document.createElement('span');
            caption.textContent = item.textContent.slice(link.textContent.length).replace(/^\s*—\s*/, '');
            link.append(caption);
            item.replaceChildren(link);
        }
    }
    if (audio) installFilter(groups, 'オーディオの例', '重ね鳴らし、SetBusGain');
    else installFilter(groups, '入力の例', '長押し、ActionSystem');
}
lessonCatalog();

function drawingGallery() {
    const motion = /^\/guides\/animation\/(?:index\.html)?$/.test(location.pathname);
    if (!motion && !/^\/guides\/graphics\/(?:drawing2d\/shapes\/|text-browser\/)?(?:index\.html)?$/.test(location.pathname)) return;
    const groups = [];
    for (const list of document.querySelectorAll('article h2 + ul, article h3 + ul')) {
        const items = Array.from(list.children);
        if (!items.length || !items.every(item => {
            const link = item.querySelector('a');
            return link?.origin === location.origin &&
                (motion ? /^\/guides\/animation\/[\w-]+\/(?:index\.html)?$/
                    : /^\/guides\/graphics\/drawing2d\/(?!shapes\/|text-quality\/)[\w-]+\/(?:index\.html)?$/).test(link.pathname);
        })) continue;
        list.classList.add('drawing-grid');
        groups.push({list, heading:list.previousElementSibling});
        for (const item of items) {
            const link = item.querySelector('a');
            const route = link.pathname.replace(/^\/guides\//, '').replace(/\/(index\.html)?$/, '');
            const slug = route.split('/').pop();
            item.dataset.terms = ((motion ? animationTerms : drawingTerms)[route] || []).join(' ');
            const caption = document.createElement('span');
            caption.textContent = item.textContent.slice(link.textContent.length).replace(/^\s*—\s*/, '');
            link.append(caption);
            item.replaceChildren(link);
            const note = motion && !motionPosters.has(slug) && '数値で試す ・ WebGPU 不要';
            if (note) {
                const badge = document.createElement('span');
                badge.className = 'drawing-note';
                badge.textContent = note;
                link.prepend(badge);
                continue;
            }
            const file = motion ? 'previews.json' : 'controls.json';
            fetch(new URL(file, link.href)).then(r => r.ok ? r.json() : null).then(story => {
                const poster = motion ? story?.[`features/animation/${slug}.md#${slug === 'easing' ? 'race' : slug}`] : story?.Poster;
                if (!poster?.startsWith('data:image/png;base64,')) return;
                const image = new Image(320, 180);
                image.alt = '';
                image.src = poster;
                link.prepend(image);
            }).catch(() => { /* Keep the ordinary link without the optional poster. */ });
        }
    }
    if (motion) return installFilter(groups, 'アニメーション', '逆再生、Hermite');
    installFilter(groups, '見本', location.pathname.includes('/text-browser/') ? '行間、DrawText' : '角丸、FillRect');
}
drawingGallery();

// DocFX modern sends "+word +word" to its module worker. Keep the theme's
// original index, snippets and navigation, but match unsegmented Japanese too.
const aliases = {
    'radio-group': ['ラジオグループ', '単一選択'],
    'check-box': ['チェック欄', '複数選択'],
    'switch': ['切り替え', 'オンオフ'],
    'slider': ['スライダ', '音量'],
    'range-slider': ['範囲指定'],
    'text-box': ['入力欄', 'テキスト入力'],
    'numeric-box': ['数値ボックス'],
    'tree-view': ['階層一覧', 'ツリー'],
    'data-grid': ['表', 'テーブル'],
    'dialog': ['モーダル', '確認画面'],
    'toast': ['トースト'],
    'expander': ['折りたたみ', 'アコーディオン'],
    'tab-view': ['タブ切り替え'],
    'combo-box': ['ドロップダウン'],
    'line-chart': ['折れ線グラフ'],
    'progress-bar': ['プログレスバー'],
};

const learningTerms = {
    'concepts/sharing': ['状態の共有', '状態を共有する', '導出値', 'Computed'],
    'concepts/lifecycle': ['状態を残す', '状態の保持', '状態のリセット', 'UseSignal', 'UseContext', 'Context', 'key'],
    'concepts/structure': ['条件分岐', '繰り返し', 'リスト表示'],
    'concepts/state': ['イベント処理', '状態管理'],
    'tutorial/products': ['商品一覧', '商品検索', '絞り込み'],
    'tutorial/game': ['ゲームメニュー', 'ポーズ', 'HUD'],
    'tutorial/draft': ['変更を取り消す', '未保存'],
    'navigation': ['ページを切り替える', '画面を切り替える'],
    'getting-started': ['クイックスタート', 'UI入門'],
};

function normalize(s) {
    return s.normalize('NFKC').toLowerCase()
        .replace(/[ぁ-ゖ]/gu, c => String.fromCharCode(c.charCodeAt(0) + 96));
}

function indexPage(page) {
    const title = normalize(page.title.split(' | ')[0]);
    const slug = page.href.match(/^guides\/ui\/components\/([^/]+)\/index\.html$/)?.[1];
    const guide = page.href.match(/^guides\/ui\/(.+)\/index\.html$/)?.[1];
    const names = slug
        ? [...title.replace(/^ui:/, '').split(/[()]/), ...(aliases[slug] || []).map(normalize)]
        : (learningTerms[guide] || []).map(normalize);
    const body = normalize([page.keywords, page.summary].join(' '));
    return { page, title, names, body };
}

function score({ title, names, body }, words) {
    let total = 0;
    for (const word of words) {
        if (names.includes(word) || title === word) total += 100;
        else if (title.includes(word)) total += 40;
        else if (names.some(name => name.includes(word))) total += 20;
        else if (body.includes(word)) total += 1;
        else return 0;
    }
    return total;
}

let pages;
self.onmessage = async ({ data }) => {
    if (data.init) {
        const response = await fetch('../index.json');
        if (!response.ok) throw new Error('Cannot load the documentation search index.');
        pages = Object.values(await response.json()).map(indexPage);
        self.postMessage({ e: 'index-ready' });
    } else if (data.q && pages) {
        const words = normalize(data.q).split(/\s+/).map(w => w.replace(/^\+/, '')).filter(Boolean);
        const results = pages.map(entry => ({ page: entry.page, rank: score(entry, words) }))
            .filter(result => result.rank > 0)
            .sort((a, b) => b.rank - a.rank || a.page.title.length - b.page.title.length)
            .map(result => result.page);
        self.postMessage({ e: 'query-ready', d: results });
    }
};

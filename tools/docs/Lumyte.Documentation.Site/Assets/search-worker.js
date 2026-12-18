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

// Match tasks as well as API names. Keep routes relative to the guide root.
const guideTerms = {
    'game/overview': ['最初のゲーム', 'ゲームを作る', 'ゲーム制作', 'コインラン', '2Dゲーム'],
    'game/movement': ['キャラクターを動かす', '移動速度', 'ゲームループ'],
    'game/collection': ['当たり判定', '衝突判定', 'スコア'],
    'game/worlds': ['World', 'WorldStack', 'Scene', 'シーン', '一時停止', 'ポーズの仕組み', '更新を止める'],
    ...drawingTerms,
    animation: ['アニメーション', 'Animation'],
    ...animationTerms,
    'graphics/rendering': ['スプライト', '画像エフェクト'],
    'graphics/gpu': ['GPU', 'GPUプログラミング', 'バリア', '画面が出ない', 'テクスチャの寿命'],
    'graphics/shaders': ['Shader', 'シェーダー', '色のブレンド', 'カラーマスク', '描画パイプライン'],
    'graphics/render-graph': ['RenderGraph', 'レンダーグラフ', '描画パス', '読み戻し', 'MarkOutput', 'ExportBuffer'],
    'execution/overview': ['Execution', '所有スレッド', 'ホスト実行', 'バッファの返却', '計上額'],
    'execution/ownership': ['メモリ管理', 'メモリの寿命', 'バッファの所有', 'MemoryManager', 'MemoryPool'],
    'pipelines/overview': ['Pipelines', '処理の順番', '依存関係', '完了通知', '分岐と合流', 'PipelineJoin'],
    'graphics/browser': ['WebGPU'],
    ...inputTerms,
    ...audioTerms,
    'state-machines/overview': ['ステートマシン', '状態遷移'],
    'resources/images': ['画像を読み込む', '画像の読み込み', 'テクスチャ'],
    'resources/settings': ['設定を保存', '設定の保存', '永続化', 'Settings', 'JSON'],
    'ui/map-view': ['MapView', 'MapRenderingMode', '地図を置く', '地図 UI', 'UI 地図', 'UI Map', 'Map UI', '地図を操作する', '地図を表示', '地図を動かす', '地図 パン', '地図 ズーム', 'パン', 'ズーム'],
    'maps/browser': ['地図 タイル切り替え', 'ズーム別のタイル', 'SourceZoom'],
    'maps/openfreemap': ['東京駅', 'OpenFreeMap', '実地図'],
    'signals/overview': ['Signal', 'リアクティブ', 'Batch', 'Effect'],
    'signals/async': ['購読を止める', 'FromAsync'],
    'diagnostics/remote': ['リモート診断', '診断サーバー'],
};

function normalize(s) {
    return s.normalize('NFKC').toLowerCase()
        .replace(/[ぁ-ゖ]/gu, c => String.fromCharCode(c.charCodeAt(0) + 96));
}

function indexPage(page) {
    const title = normalize(page.title.split(' | ')[0]);
    const slug = page.href.match(/^guides\/ui\/components\/([^/]+)\/index\.html$/)?.[1];
    const route = page.href.match(/^guides\/(.+)\/index\.html$/)?.[1];
    const guide = route?.startsWith('ui/') ? route.slice(3) : undefined;
    const names = slug
        ? [...title.replace(/^ui:/, '').split(/[()]/), ...(aliases[slug] || []).map(normalize)]
        : (learningTerms[guide] || guideTerms[route] || []).map(normalize);
    // A qualified search such as アニメーション 一時停止 distinguishes shared terms.
    const motion = route?.startsWith('animation/');
    const input = route?.startsWith('input/');
    const audio = route?.startsWith('audio/');
    const body = normalize([page.keywords, page.summary].join(' '));
    return { page, title, names, body, motion, input, audio };
}

function score({ title, names, body, motion, input, audio }, words) {
    if (names.includes(words.join(' '))) return 110 * words.length;
    let total = 0;
    for (const word of words) {
        if (motion && words.length > 1 && (word === 'アニメーション' || word === 'animation')) total += 100;
        else if (audio && words.length > 1 && ['オーディオ', '音声', 'audio'].includes(word)) total += 100;
        else if (input && words.length > 1 && (word === '入力' || word === 'input')) total += 100;
        else if (names.includes(word) || title === word) total += 100;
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
        pages = Object.values(await response.json()).filter(page =>
            !/^guides\/signals\/(getting-started|values|computed|effects|batching)\/index\.html$/.test(page.href)
        ).map(indexPage);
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

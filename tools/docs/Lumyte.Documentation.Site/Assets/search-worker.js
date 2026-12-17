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
    'graphics/drawing2d/shapes': ['2D描画', '2D 描画', '図形を描く', '円を描く', 'Canvas2D'],
    'graphics/drawing2d/paint': ['描画Playground', '塗り', '色を変える'],
    'graphics/text-browser': ['文字を描く', 'フォント', '文字描画'],
    'graphics/drawing2d/strokes': ['線の太さ', '線を描く', '線端', '接合', 'ストローク', 'StrokeStyle2D', 'StrokePath'],
    'graphics/drawing2d/curves': ['ベジェ曲線', '制御点', '曲線', 'QuadraticTo', 'パスを描く'],
    'graphics/drawing2d/paths': ['塗り規則', '穴を開ける', 'FillPath', 'FillRule2D', 'EvenOdd', 'NonZero'],
    'graphics/drawing2d/gradients': ['グラデーション', '色の変化', 'LinearGradient', 'RadialGradient', 'ColorStop2D'],
    'graphics/drawing2d/transform': ['座標変換', '回転', '拡大率', '反転', 'Rotate', 'Scale'],
    'graphics/drawing2d/clip': ['クリップ', 'クリッピング', '切り抜き', 'ClipRect', 'ClipPath'],
    'graphics/drawing2d/layers': ['レイヤー', '合成', '不透明度', 'CompositeMode2D', 'PaintGraph2D'],
    'graphics/rendering': ['SVG', 'スプライト', '画像を描く', '画像エフェクト'],
    'graphics/gpu': ['GPU', 'GPUプログラミング', 'バリア', '画面が出ない', 'テクスチャの寿命'],
    'graphics/shaders': ['Shader', 'シェーダー', 'ブレンド', 'カラーマスク', '描画パイプライン'],
    'graphics/render-graph': ['RenderGraph', 'レンダーグラフ', '描画パス', '読み戻し', 'MarkOutput', 'ExportBuffer'],
    'execution/overview': ['Execution', '所有スレッド', 'ホスト実行', 'バッファの返却', '計上額'],
    'execution/ownership': ['メモリ管理', 'メモリの寿命', 'バッファの所有', 'MemoryManager', 'MemoryPool'],
    'pipelines/overview': ['Pipelines', '処理の順番', '依存関係', '完了通知', '分岐と合流', 'PipelineJoin'],
    'graphics/browser': ['WebGPU'],
    'input/overview': ['キーの割り当て', 'キー割り当て', 'キーコンフィグ', 'キーを変える', 'キーボード', 'ゲームパッド'],
    'audio/browser': ['音を鳴らす', '音を出す', '効果音', '効果音を鳴らす', '音声を再生', 'Web Audio', 'WebAudio', 'BGM'],
    'audio/openal': ['OpenAL'],
    'animation/player': ['アニメーションプレイヤー', '再生速度', 'シーク', 'Timeline', 'タイムライン', 'AnimationPlayback'],
    'animation/easing': ['イージング', 'Easing', '補間'],
    'animation/overview': ['Tween', 'フェード'],
    'state-machines/overview': ['ステートマシン', '状態遷移'],
    'resources/images': ['画像を読み込む', '画像の読み込み', 'テクスチャ'],
    'resources/settings': ['設定を保存', '設定の保存', '永続化', 'Settings', 'JSON'],
    'maps/browser': ['地図を表示', '地図を動かす', 'パン', 'ズーム'],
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
    const body = normalize([page.keywords, page.summary].join(' '));
    return { page, title, names, body };
}

function score({ title, names, body }, words) {
    if (names.includes(words.join(' '))) return 110 * words.length;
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

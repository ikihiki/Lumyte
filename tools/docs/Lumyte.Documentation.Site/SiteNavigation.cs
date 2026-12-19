using System.Net;
using System.Text;
using System.Text.Json;

namespace Lumyte.Documentation.Site;

/// <summary>Builds the reader-facing hierarchy independently of source file locations.</summary>
public static class SiteNavigation
{
    private static readonly (string Key, string Name)[] _categories =
    [
        ("game", "はじめてのゲーム制作"), ("graphics", "2D 描画とグラフィックス"),
        ("input", "入力"), ("animation", "アニメーション"), ("audio", "オーディオ"),
        ("resources", "画像・音声と設定の保存"), ("maps", "地図"), ("ui", "UI・アプリケーション"),
        ("signals", "状態とリアクティブ処理"), ("state-machines", "状態機械"),
        ("composition", "宣言的な構成"), ("mathematics", "数学"),
        ("platform", "ウィンドウ・プラットフォーム"), ("execution", "実行基盤"),
        ("pipelines", "パイプライン"), ("diagnostics", "診断"), ("development", "開発用ツール"),
    ];

    // Order by what the reader can try, not by file name or backend.
    private static readonly (string Name, (string Page, string Task)[] Topics)[] _guideSections =
    [
        ("まず試す", [
            ("game/README", "コインを5枚集めるミニゲームを遊ぶ"),
            ("graphics/drawing2d/shapes", "ポインターとクリックで図形を動かす"),
            ("maps/browser", "ズーム別に読み込むタイルを比較する"),
            ("composition/README", "親のグリッドと子の配置を切り分ける"),
            ("mathematics/README", "8 ビットの色を描画用の値に直す"),
            ("signals/README", "値の変更から購読までを5つの例で試す"),
            ("state-machines/README", "許可した操作だけを受け付ける"),
            ("resources/README", "同じファイルを別用途に使い分ける"),
            ("pipelines/README", "処理の順序と依存関係を組み立てる"),
            ("execution/README", "仕事を進めるスレッドと完了時点を調べる"),
            ("platform/windows", "Windows で単一ウィンドウを開く"),
            ("diagnostics/README", "サーバーなしで診断コマンドを読む"),
        ]),
        ("作って学ぶ", [
            ("game/movement", "入力を移動量に変え、画面の中に収める"),
            ("game/collection", "距離で当たりを判定し、得点を一度だけ増やす"),
            ("game/worlds", "ポーズ中は更新だけを止める"),
            ("execution/ownership", "非同期処理が読み終わるまでバッファを保持する"),
            ("resources/images", "ファイルから描画までの手順を追う"),
            ("resources/settings", "音量を保存して次の起動で読み込む"),
            ("maps/README", "ローカルの地図を起動する"),
            ("maps/openfreemap", "通信と帰属の条件を確認して東京駅を表示する"),
            ("signals/async", "値を残したまま通知を止める"),
        ]),
        ("音を鳴らす", [
            ("audio/lessons/first", "音を出すまでの 3 つの役割を知る"),
            ("audio/lessons/clips", "同じ音で 2 つの再生位置を持つ"),
            ("audio/lessons/pcm", "同じ値の列を異なる速さで読む"),
            ("audio/lessons/stereo", "片側ずつ鳴らしてチャンネルの順番を調べる"),
            ("audio/lessons/wave", "ヘッダーを読み、PCM と形式を一緒に渡す"),
        ]),
        ("再生と位置", [
            ("audio/lessons/transport", "一時停止と停止でどこに戻るか比べる"),
            ("audio/lessons/seek", "秒数を PCM フレームに換算して指定する"),
            ("audio/lessons/loop", "先頭への折り返しを観察する"),
            ("audio/lessons/endpoint", "同じ終端指定をループあり・なしで比較する"),
            ("audio/lessons/snapshot", "Play 直後と Update 後の値を比較する"),
        ]),
        ("音量と同時再生", [
            ("audio/lessons/gain", "音を消しても位置が進むことを確かめる"),
            ("audio/lessons/mixer", "Master・Music・Effects を独立して調整する"),
            ("audio/lessons/overlap", "再生中の Play と別 Voice を聴き比べる"),
            ("audio/lessons/pool", "3 回目の入力でどの音を切るか決める"),
            ("audio/lessons/crossfade", "1 本のつまみから 2 つの Gain を決める"),
        ]),
        ("ゲームとリソース", [
            ("audio/lessons/game", "再開すべき音を記録して BGM だけを止める"),
            ("audio/resources", "読み込んだ Clip を共有し、最後に返す"),
            ("audio/recovery", "音声出力を失ったときに再構築する"),
        ]),
        ("実行環境と診断", [
            ("audio/browser", "Web Audio の出力を開始し、無音の原因を調べる"),
            ("audio/openal", "デスクトップに出力する"),
            ("audio/execution", "音声操作を所有スレッドへ渡す"),
            ("audio/execution-browser", "ホストの更新と非同期処理を組み合わせる"),
            ("audio/contracts", "バックエンド共通の再生条件を検証する"),
        ]),
        ("最初の入力", [
            ("input/README", "ジャンプのキーを変更して押し直す"),
            ("input/monitor", "キーを押した順番と操作の状態を見る"),
            ("input/records", "同じフレームで押して離した入力を拾う"),
        ]),
        ("デバイス別の操作", [
            ("input/keyboard", "長く押してもジャンプが連発しないようにする"),
            ("input/mouse", "クリックした位置と現在位置を分ける"),
            ("input/touch", "複数の指を追い、途中で取り消す"),
            ("input/pen", "筆圧の応答を変えて線幅を比べる"),
            ("input/gamepad", "ボタン・スティック・トリガーの違いを試す"),
        ]),
        ("操作と場面", [
            ("input/actions", "複数の入力を同じジャンプに割り当てる"),
            ("input/threshold", "トリガーの押下と解放に別々のしきい値を設ける"),
            ("input/movement", "キーボードと仮想キーでプレイヤーを動かす"),
            ("input/devices", "入力元を一つに限定する"),
            ("input/contexts", "メニュー操作をゲームより優先する"),
            ("input/menu", "Escape と Start で画面を切り替える"),
        ]),
        ("操作の認識", [
            ("input/press", "押した瞬間だけ反応する"),
            ("input/hold", "チャージが成立する時間を変える"),
            ("input/multi-tap", "ダブルタップの間隔を調整する"),
            ("input/chord", "押したまま別のキーを重ねる"),
            ("input/sequence", "コマンドの順序と制限時間を判定する"),
            ("input/buffer", "着地直前の入力を一度だけ使う"),
        ]),
        ("入力の加工と仮想コントローラー", [
            ("input/correction", "小さな揺れを除いた値と元の値を比べる"),
            ("input/smoothing", "スティックの追従速度を調整する"),
            ("input/virtual-stick", "指の移動を方向とスワイプに変換する"),
            ("input/gestures", "2 点の距離と角度から操作を読み取る"),
        ]),
        ("キー設定と診断", [
            ("input/rebind", "次に押したキーを候補にして確定する"),
            ("input/conflicts", "拒否・共有・置き換えを適用前に比べる"),
            ("input/settings", "キー設定を JSON に変換して復元する"),
            ("input/replay", "入力の間隔を保って再現する"),
            ("input/diagnostics", "機器・割り当て・認識のどこで止まったかを調べる"),
        ]),
        ("時刻と値", [
            ("animation/README", "時刻から透明度を求め、表示に反映する流れを知る"),
            ("animation/player", "再生・一時停止・シークと速度変更を試す"),
            ("animation/channels", "型付きの出力から位置と表示名を受け取る"),
        ]),
        ("補間と軌道", [
            ("animation/easing", "同じ時間で異なる動きを比べる"),
            ("animation/keyframes", "時刻ごとに高さを指定し、頂点を変える"),
            ("animation/hold", "連続した値と段階的な値を見比べる"),
            ("animation/timing", "時間に対する進みとオーバーシュートを読む"),
            ("animation/path", "制御点で移動経路の曲がり方を変える"),
            ("animation/hermite", "秒あたりの接線で動きのつながりを調整する"),
            ("animation/rotation", "角度の境目をまたいで短い側へ回す"),
        ]),
        ("動きの組み合わせ", [
            ("animation/sequence", "横移動と上昇の開始時刻を組み替える"),
            ("animation/stagger", "別々の開始位置に同じ伸縮アニメーションを配置する"),
            ("animation/reverse", "先頭に戻して繰り返す動きと、戻りも再生する動きを比べる"),
            ("animation/remap", "再生時刻から元のアニメーションのどこを読むかを決める"),
            ("animation/blend", "同じ時刻の 2 つの位置と重みから結果を作る"),
        ]),
        ("再生とイベント", [
            ("animation/controls", "一時停止・中断・再開で位置と出力がどう変わるか調べる"),
            ("animation/loop", "再生位置・完了フラグ・状態を周期の境界で読む"),
            ("animation/fill", "トラックの終了直後と次の更新で、値の有無を比較する"),
            ("animation/markers", "歩行の左右の足音を、時刻を飛び越えても順番に受け取る"),
        ]),
        ("状態遷移", [
            ("animation/state-machine", "再生の終了を次の状態への合図にする"),
            ("animation/transitions", "移動中にジャンプを優先し、地上に戻ったら再判定する"),
            ("animation/state-events", "着地の発生時刻、待機を観測した時刻、遷移後の値を見分ける"),
        ]),
        ("基本図形とパス", [
            ("graphics/drawing2d/rect", "矩形を塗る"),
            ("graphics/drawing2d/rounded-rect", "角を丸める"),
            ("graphics/drawing2d/paint", "円の半径と色を変える"),
            ("graphics/drawing2d/line", "始点と終点を決めて線を引く"),
            ("graphics/drawing2d/strokes", "線の幅・端・接合を比べる"),
            ("graphics/drawing2d/curves", "制御点で曲がり方を変える"),
            ("graphics/drawing2d/paths", "塗り規則で穴を開ける"),
            ("graphics/drawing2d/mesh", "三角形の頂点と濃さを変える"),
        ]),
        ("変換と塗り", [
            ("graphics/drawing2d/transform", "原点を移して回転・拡大する"),
            ("graphics/drawing2d/clip", "矩形の窓から風景をのぞく"),
            ("graphics/drawing2d/clip-path", "複数の窓を一つの範囲にする"),
            ("graphics/drawing2d/gradients", "色の位置と繰り返しを変える"),
            ("graphics/drawing2d/layers", "重なりの色と不透明度を比べる"),
        ]),
        ("画像と描画の再利用", [
            ("graphics/drawing2d/image", "画像の一部を切り出して配置する"),
            ("graphics/drawing2d/mask", "濃淡を使って塗りを見せる"),
            ("graphics/drawing2d/distance-field", "輪郭までの距離から描く"),
            ("graphics/drawing2d/content", "一度記録した絵を並べる"),
            ("graphics/drawing2d/packets", "絵を登録し、準備の単位を決める"),
        ]),
        ("SVG と地図", [
            ("graphics/drawing2d/svg", "アイコンを一度読み、異なる倍率で並べる"),
            ("graphics/drawing2d/map", "タイルの形とスタイルから道路や建物を描く"),
        ]),
        ("文字システム", [
            ("graphics/text-browser", "フォントの登録から段落の配置、描画までを知る"),
            ("graphics/drawing2d/text-quality", "同じ文字の再利用と距離場の準備を選ぶ"),
        ]),
        ("文字を配置する", [
            ("graphics/drawing2d/text", "文字を指定位置に置く"),
            ("graphics/drawing2d/text-fonts", "日本語と英数字で書体を使い分ける"),
            ("graphics/drawing2d/text-wrap", "行の幅を決めて自動改行する"),
            ("graphics/drawing2d/text-align", "見出しや数値を左右・中央に揃える"),
            ("graphics/drawing2d/text-spacing", "文字と行の間隔を調整する"),
            ("graphics/drawing2d/text-bounds", "輪郭と空白を含む範囲を測る"),
        ]),
        ("文字を装飾・解析する", [
            ("graphics/drawing2d/text-style", "一部だけ色やサイズを変える"),
            ("graphics/drawing2d/text-run", "背景から浮き上がる縁を付ける"),
            ("graphics/drawing2d/text-glyphs", "同じ字形の列を別の倍率で使う"),
            ("graphics/drawing2d/text-bidi", "右から左へ読む文章を並べる"),
            ("graphics/drawing2d/text-features", "合字と字詰めを切り替える"),
            ("graphics/drawing2d/text-color", "カラーグリフの色を変える"),
            ("graphics/drawing2d/text-selection", "キャレットと選択範囲を描く"),
        ]),
        ("重ねて描く", [
            ("graphics/rendering", "図形から画像・SVG・レイヤーへ進む"),
        ]),
        ("GPU プログラミング", [
            ("graphics/gpu", "1 フレームの記録・送信・完了を追う"),
            ("graphics/shaders", "ブレンドとマスクで結果を変える"),
            ("graphics/render-graph", "不要なパスの除去と画像の読み戻しを追う"),
        ]),
        ("実行環境・連携", [
            ("graphics/browser", "WebGPU の制限値を調べる"),
            ("graphics/native", "Vulkan と wgpu を比べる"),
            ("graphics/direct3d12", "ハードウェアと WARP を切り替える"),
            ("diagnostics/remote", "別プロセスのゲームと接続する"),
            ("diagnostics/ui-game", "ゲーム側で操作対象を公開する"),
            ("diagnostics/ui-operator", "操作側から対象を選んで入力を送る"),
        ]),
        ("実装と検証", [
            ("graphics/contracts", "バッファやテクスチャの契約を検証する"),
            ("maps/fixture", "手作りのベクトルタイルを確認する"),
            ("development/cef-helper", "エンジンなしでプロセス間通信を検証する"),
            ("development/cef-probe", "CEF のネイティブ依存を確認する"),
        ]),
    ];

    // Keep the learning order, labels and task descriptions identical in the index and sidebar.
    private static readonly (string Name, (string Page, string Task)[] Topics)[] _uiSections =
    [
        ("はじめに", [
            ("getting-started", "最初のクリックから表示の更新まで"),
            ("overview", "Widget・Element・ホストの役割を知る"),
            ("showcase", "動く完成例から題材を選ぶ"),
        ]),
        ("チュートリアル：設定画面", [
            ("tutorial", "完成版を触ってから全9回で作る"),
            ("tutorial/screen", "見出しと項目を置く"),
            ("tutorial/layout", "外周と列の余白を分ける"),
            ("tutorial/actions", "イベントで Signal に書き込む"),
            ("tutorial/state", "通知と消音の表示を揃える"),
            ("tutorial/inputs", "数値とつまみを同期する"),
            ("tutorial/reuse", "通知音と音楽の調整を分ける"),
            ("tutorial/draft", "保存と取り消しを作る"),
            ("tutorial/navigation", "入力を残して表示を切り替える"),
            ("tutorial/launch", "同じ画面を二つの環境で実行する"),
        ]),
        ("チュートリアル：応用", [
            ("tutorial/products", "在庫と検索、並べ替え、詳細をつなぐ"),
            ("tutorial/game", "HUD からポーズと設定へ移る"),
        ]),
        ("UI の記述", [
            ("concepts/declarative", "引数、子とスロットを読み解く"),
            ("concepts/structure", "データを絞り込んで行を作る"),
            ("functions", "普通の関数と関数コンポーネントを使い分ける"),
        ]),
        ("インタラクション", [
            ("concepts/state", "イベントで表示を変える"),
            ("concepts/input", "フォーカスを移して決定する"),
        ]),
        ("状態の管理", [
            ("concepts/sharing", "独立・共有・導出を比べる"),
            ("concepts/lifecycle", "状態の保持・リセットと Context を試す"),
        ]),
        ("レイアウトとスタイリング", [
            ("layout", "余白を取り、部品を並べる"),
            ("concepts/layout", "サイズとクリック範囲を揃える"),
        ]),
        ("テーマとスタイル", [
            ("styling", "テーマとStyleを使い始める"),
            ("styling/theme", "色と部品の既定値を定義する"),
            ("styling/scopes", "継承と上書きを比べる"),
            ("styling/typography", "文字の全設定とフォント供給を調べる"),
            ("styling/button", "Buttonの状態別外観を指定する"),
            ("styling/switching", "実行中にテーマを切り替える"),
            ("styling/custom", "独自部品の設定を登録する"),
            ("styling/reference", "部品ごとの対応範囲を調べる"),
        ]),
        ("レシピ集", [
            ("recipes", "複数の部品を組み合わせる"),
            ("recipes/toolbar-status", "操作群と状態欄を作る"),
            ("recipes/persistent-messages", "残る警告と結果を表示する"),
        ]),
        ("入力と表示", [
            ("controls", "オンとオフを切り替える"),
            ("numeric", "数値の範囲と刻みを決める"),
            ("media", "画像や進捗を表示する"),
            ("map-view", "地図を UI に置き、ドラッグとホイールで動かす"),
            ("charts/line-chart", "複数の値を折れ線で比較する"),
            ("charts/navigation", "チャートのzoom・pan・Touch pinchを設定する"),
            ("charts/observatory", "架空のショップの監視ダッシュボードを試す"),
            ("charts/virtual-data", "大量の折れ線データを仮想ページと間引きで表示する"),
            ("text-editing", "Windowsで文字を入力する"),
        ]),
        ("一覧と大量データ", [
            ("collections", "候補から一つ選ぶ"),
            ("scroll", "表示範囲を移動する"),
            ("virtualization", "見える行だけを作る"),
            ("tree-view", "階層を展開する"),
            ("data-grid", "列を揃えて表を作る"),
        ]),
        ("表示の切り替えと重ね合わせ", [
            ("tabs", "タブで内容を切り替える"),
            ("popup", "一時的な表示とフォーカスを管理する"),
            ("menus", "操作の候補やヒントを見せる"),
            ("dialogs", "確認を求める、結果を知らせる"),
        ]),
        ("ページと遷移", [
            ("navigation", "ホームから詳細画面へ進む"),
            ("navigation-browser", "ブラウザーでページを切り替える"),
            ("pages", "画面ごとに必要なサービスを渡す"),
            ("pages-browser", "設定を引き継いだまま詳細ページを開く"),
            ("transitions", "画面の出入りをアニメーションにする"),
            ("transitions-browser", "ブラウザーで遷移の途中を確認する"),
        ]),
        ("アプリケーションとホスト", [
            ("application-browser", "ブラウザーで標準ホストを使う"),
            ("desktop", "デスクトップで起動する"),
            ("webview", "準備前の要求を保留する"),
            ("webview-cef", "CEF でページを埋め込む"),
        ]),
        ("テストとデバッグ", [
            ("headless", "ウィンドウなしで入力と配置を確かめる"),
            ("automation-host", "自動操作を実行する"),
            ("capture-diagnostics", "描画診断を受け取る"),
            ("troubleshooting", "症状と対処を確認する"),
        ]),
        ("高度なトピック", [
            ("browser", "ブラウザーの入力と描画を自分でつなぐ"),
            ("rendering", "ネイティブの描画ループに組み込む"),
            ("contracts", "ホストが共有する型を調べる"),
        ]),
        ("リファレンス", [
            ("components", "見た目と名前で選ぶ"),
            ("api", "引数と宣言を名前から引く"),
            ("charts/reference", "チャートの引数・座標・選択状態を調べる"),
        ]),
        ("部品：基本と表示", [
            ("components/button", "保存や送信などの操作を実行します"),
            ("components/text", "編集しない文字を表示します"),
            ("components/image", "準備済みの画像を表示します"),
            ("components/icon", "小さな図形を決まった領域に収めて表示します"),
            ("components/rectangle", "色面を描きます"),
            ("components/separator", "異なるグループを一本の線で分けます"),
            ("components/busy-indicator", "残り時間や総数がまだ分からないことを示します"),
            ("components/progress-bar", "完了量が分かる処理の進み具合を示します"),
        ]),
        ("部品：チャート", [
            ("components/line-chart", "数値の組を線で結び、推移を比較します"),
            ("components/scatter-chart", "観測したX/Yの組を独立した点として表示します"),
            ("components/chart-scale", "複数のPlotへ共通のX/Y座標と描画領域を渡します"),
            ("components/line-plot", "ChartScale内に、観測点を入力順に結ぶ線を描きます"),
            ("components/scatter-plot", "ChartScale内に、観測した位置の点マーカーを描きます"),
            ("components/chart-legend", "系列の色・名前と、線や点の記号を表示します"),
        ]),
        ("部品：入力と選択", [
            ("components/switch", "通知など、切り替えると即座に反映される二択です"),
            ("components/check-box", "独立した項目の確認や複数選択に使います"),
            ("components/radio-group", "候補のうち一つだけを有効にします"),
            ("components/radio-button", "RadioGroup の中で一つの候補を表します"),
            ("components/toggle-button", "お気に入りのように、押した後も選択が残るボタンです"),
            ("components/slider", "音量のような値を範囲から選びます"),
            ("components/search-box", "検索する（SearchBox）"),
            ("components/tag-input", "複数のタグを入力する（TagInput）"),
            ("components/breadcrumb", "階層位置を示す（Breadcrumb）"),
            ("components/pagination", "ページを切り替える（Pagination）"),
            ("components/stepper", "手順と進捗を示す（Stepper）"),
            ("components/color-picker", "RGBAと透明度を選びます"),
            ("components/range-slider", "価格帯など、下端と上端を一つの範囲として操作します"),
            ("components/numeric-box", "金額や倍率をキーボードから正確に指定します"),
            ("components/text-box", "ユーザーが編集できる文字列を扱います"),
            ("components/text-area", "改行を含む文章を編集します"),
            ("components/password-box", "本文をマスクして入力します"),
            ("components/autocomplete", "入力から候補を絞って選択します"),
            ("components/date-picker", "範囲付きの日付を直接入力します"),
            ("components/time-picker", "分精度の時刻を直接入力します"),
            ("components/ime-candidate-view", "変換中の候補一覧をアプリ側で表示します"),
        ]),
        ("部品：レイアウト", [
            ("components/stack", "設定の項目を順番に並べます"),
            ("components/flex", "限られた幅を子に分けます"),
            ("components/grid", "項目名と値を複数行で揃えます"),
            ("components/wrap", "タグなどを幅に収まるだけ一行に並べます"),
            ("components/panel", "背景の上にラベルなどを重ねます"),
            ("components/sized-box", "余白や固定寸法の領域を確保します"),
            ("components/scroll-view", "決まった大きさの枠で長い内容を表示します"),
            ("components/scroll-bar", "表示領域の位置を別の部品から変更します"),
            ("components/split-view", "境界の操作でペイン配分を変更します"),
        ]),
        ("部品：フォーム", [
            ("components/form-field", "ラベル・入力欄・検証表示を関連付けます"),
            ("components/validation-message", "アプリケーションの検証結果を表示します"),
        ]),
        ("部品：一覧とデータ", [
            ("components/items-repeater", "同じ形式を繰り返し、選択を必要としない一覧を作ります"),
            ("components/list-box", "全候補を並べて比較し、一つを選択します"),
            ("components/combo-box", "普段は選択結果だけを表示し、必要なときだけ候補を開きます"),
            ("components/tree-view", "フォルダーとファイルなど、親子関係と開閉状態を示します"),
            ("components/data-grid", "商品名・価格・在庫を行と列で比較します"),
        ]),
        ("部品：切り替えと通知", [
            ("components/tab-view", "同じ領域で複数の内容を切り替えます"),
            ("components/tab-item", "一つの見出しと切り替え先の内容を組にします"),
            ("components/expander", "概要を残したまま補足を開閉します"),
            ("components/menu", "保存と印刷のように複数の命令を並べます"),
            ("components/menu-item", "メニュー内の一つの命令、チェック項目、サブメニューへの入口です"),
            ("components/tooltip", "入力を奪わず、操作の補足を一時表示します"),
            ("components/popup", "ある部品を起点として一時的な操作領域を開きます"),
            ("components/dialog", "削除など、続ける前に回答が必要な操作に使います"),
            ("components/dialog-content", "見出し、本文、操作、閉じるボタンを分けて配置します"),
            ("components/toast", "保存完了など、返事が要らない結果を知らせます"),
            ("components/toast-host", "ToastController に追加した通知を画面に配置します"),
            ("components/web-view", "Web コンテンツをアプリの中に組み込みます"),
        ]),
    ];

    /// <summary>Writes section and category landing pages and their nested DocFX tables of contents.</summary>
    /// <param name="staging">DocFX input directory.</param>
    /// <param name="pages">Source-to-output route map.</param>
    /// <param name="titles">Source document titles.</param>
    public static void Write(string staging, IReadOnlyDictionary<string, string> pages, IReadOnlyDictionary<string, string> titles)
    {
        string rootToc = """
            - name: ホーム
              href: index.md
            - name: 利用ガイド
              href: guides/
            - name: サンプル
              href: samples/index.md
            - name: 開発
              href: development/index.md
            - name: 設計
              href: design/index.md
            """;
        File.WriteAllText(Path.Combine(staging, "toc.yml"), rootToc);
        var toc = new StringBuilder("- name: 利用ガイドの読み方\n  href: index.md\n");
        var index = new StringBuilder("\n## 機能から探す\n\n");
        IOrderedEnumerable<IGrouping<string, KeyValuePair<string, string>>> categories = pages.Where(p => p.Key.StartsWith("docs/features/", StringComparison.Ordinal))
            .GroupBy(p => p.Key.Split('/')[2], StringComparer.Ordinal)
            .OrderBy(g => CategoryOrder(g.Key)).ThenBy(g => g.Key, StringComparer.Ordinal);
        foreach (IGrouping<string, KeyValuePair<string, string>> category in categories)
        {
            string name = _categories.FirstOrDefault(c => c.Key == category.Key).Name ?? category.Key;
            string directory = Path.Combine(staging, "guides", category.Key);
            Directory.CreateDirectory(directory);

            // Keep the shared map samples and their old index reachable, but enter via 2D or UI.
            if (category.Key != "maps")
            {
                toc.Append("- name: ").AppendLine(JsonSerializer.Serialize(name));
                toc.Append("  href: ").Append(category.Key).AppendLine("/");
                index.Append("- [").Append(name).Append("](").Append(category.Key).AppendLine("/index.md)");
            }

            bool ui = category.Key == "ui";
            var landing = new StringBuilder("# " + name + "\n\n");
            landing.AppendLine(category.Key switch
            {
                "ui" => "初めての方はクイックスタートでボタンを押し、次に設定画面を作ってみましょう。各例は前のページのコードなしで試せます。",
                "audio" => "端末の音量を下げて、[最初の効果音](lessons/first/index.md) → [再生と一時停止](lessons/transport/index.md) → [BGM と効果音](lessons/mixer/index.md) の順に試せます。WebGPU は不要です。「実行」で準備し、プレイヤーのボタンを押すまで音は鳴りません。",
                "input" => "[キーを変えてジャンプ](overview/index.md) → [入力モニター](monitor/index.md) → [キャラクターを動かす](movement/index.md) の順に試せます。各例は WebGPU 不要です。機器がないときは画面のキーや固定操作を使ってください。",
                "animation" => "[時刻と値の入門](overview/index.md)から始めるか、[プレイヤー](player/index.md)で動きを止めてみましょう。画像付きの例はタッチ端末や WebGPU が使えない環境でも SVG で再生できます。数値の例は 1 ステップずつ試せます。",
                "graphics" => "[基本図形](drawing2d/shapes/index.md) ／ [SVG を描く](drawing2d/svg/index.md) ／ [地図を描く](drawing2d/map/index.md) ／ [文字システム](text-browser/index.md)\n\n各 Playground では見本と C# が一緒に変わります。SVG と地図は WebGPU がなくても操作できます。他の描画例は初期画像とコードを確認できます。",
                "maps" => "[2D で地図を描く](../graphics/drawing2d/map/index.md) ／ [UI に地図を置く](../ui/map-view/index.md)\n\n配色と線幅は 2D、ドラッグとズームは UI の Playground で試せます。どちらも次の地図サンプルと同じ同梱データを使います。",
                _ => "目的に合う項目を選んでください。各例は単独で読めます。",
            }).AppendLine();
            if (ui)
            {
                landing.AppendLine("[クイックスタート](getting-started/index.md) ／ [仕組みを知る](overview/index.md) ／ [部品を探す](components/index.md) ／ [地図を置く](map-view/index.md) ／ [API](api/index.md) ／ [症状から調べる](troubleshooting/index.md)").AppendLine();
                landing.AppendLine("**作って学ぶ**　[設定画面](tutorial/index.md) → [商品管理アプリ](tutorial/products/index.md) → [ゲームメニュー](tutorial/game/index.md)").AppendLine();
            }

            var localToc = new StringBuilder("- name: この機能の目次\n  href: index.md\n");
            IEnumerable<TopicLink> topics = category.Where(p => !IsConsolidatedSignal(p.Key))
                .Select(p => new TopicLink(p.Value, titles[p.Key], Describe(p.Key, ui)));
            foreach (IGrouping<int, TopicLink> section in topics.GroupBy(p => p.Topic.Section).OrderBy(g => g.Key))
            {
                (string Name, (string Page, string Task)[] Topics)[] sections = ui ? _uiSections : _guideSections;
                string sectionName = section.Key < sections.Length ? sections[section.Key].Name : "その他";
                landing.Append("## ").AppendLine(sectionName).AppendLine();
                localToc.Append("- name: ").AppendLine(sectionName).AppendLine("  items:");
                foreach (TopicLink page in section.OrderBy(p => p.Topic.Order).ThenBy(p => p.Title, StringComparer.Ordinal).ThenBy(p => p.Value, StringComparer.Ordinal))
                {
                    string route = page.Value.Substring(("guides/" + category.Key + "/").Length).Replace(".html", ".md", StringComparison.Ordinal);
                    string title = ui && page.Title.StartsWith("UI：", StringComparison.Ordinal) ? page.Title.Substring(3) : page.Title;
                    landing.Append("- [").Append(title.Replace("[", "\\[", StringComparison.Ordinal).Replace("]", "\\]", StringComparison.Ordinal)).Append("](").Append(route).Append(')');
                    if (page.Topic.Task is string task)
                    {
                        landing.Append(" — ").Append(task);
                    }

                    landing.AppendLine();
                    string label = ui && route.StartsWith("components/", StringComparison.Ordinal) && title.EndsWith('）') && title.Contains('（')
                        ? title[(title.LastIndexOf('（') + 1)..^1]
                        : title;
                    localToc.Append("  - name: ").AppendLine(JsonSerializer.Serialize(label));
                    localToc.Append("    href: ").AppendLine(JsonSerializer.Serialize(route));
                }

                landing.AppendLine();
            }

            File.WriteAllText(Path.Combine(directory, "index.md"), landing.ToString());
            File.WriteAllText(Path.Combine(directory, "toc.yml"), localToc.ToString());
        }

        File.AppendAllText(Path.Combine(staging, "guides", "index.md"), index.ToString());
        File.WriteAllText(Path.Combine(staging, "guides", "toc.yml"), toc.ToString());
    }

    /// <summary>Retains old guide URLs with an accessible link and CSP-compatible client-side navigation.</summary>
    /// <param name="output">Generated HTML directory.</param>
    /// <param name="pages">Source-to-output route map.</param>
    public static void WriteLegacyPages(string output, IReadOnlyDictionary<string, string> pages)
    {
        File.WriteAllText(Path.Combine(output, "legacy-navigation.js"), "const target = document.querySelector('a[data-moved-to]'); if (target) location.replace(target.getAttribute('href') + location.search + location.hash);\n");
        foreach (KeyValuePair<string, string> page in pages.Where(p => p.Key.StartsWith("docs/features/", StringComparison.Ordinal)))
        {
            string oldRoute = page.Key.Substring("docs/".Length);
            if (oldRoute == "features/ui/functions.md")
            {
                oldRoute = "features/ui/function-components.md";
            }

            oldRoute = oldRoute.EndsWith("/README.md", StringComparison.Ordinal)
                ? oldRoute[..^"README.md".Length] + "index.html" : oldRoute[..^3] + "/index.html";
            string file = Path.Combine(output, oldRoute);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            string target = "/" + page.Value[..^"index.html".Length];
            string html = "<!doctype html><html lang=\"ja\"><meta charset=\"utf-8\"><title>ページの移転 | Lumyte Docs</title><link rel=\"canonical\" href=\"" + WebUtility.HtmlEncode(target)
                + "\"><main><h1>ページを移転しました</h1><p><a data-moved-to href=\"" + WebUtility.HtmlEncode(target)
                + "\">新しい利用ガイドへ</a></p></main><script src=\"/legacy-navigation.js\"></script></html>";
            File.WriteAllText(file, html);
        }
    }

    private static int CategoryOrder(string key)
    {
        int order = Array.FindIndex(_categories, c => c.Key == key);
        return order < 0 ? int.MaxValue : order;
    }

    private static bool IsConsolidatedSignal(string source) => source.StartsWith("docs/features/signals/", StringComparison.Ordinal)
        && Path.GetFileName(source) is "getting-started.md" or "values.md" or "computed.md" or "effects.md" or "batching.md";

    private static (int Section, int Order, string? Task) Describe(string source, bool ui)
    {
        (string Name, (string Page, string Task)[] Topics)[] sections = ui ? _uiSections : _guideSections;
        string prefix = ui ? "docs/features/ui/" : "docs/features/";
        string page = source[prefix.Length..^3];
        for (int section = 0; section < sections.Length; section++)
        {
            (string Page, string Task)[] topics = sections[section].Topics;
            int index = Array.FindIndex(topics, t => t.Page == page);
            if (index >= 0)
            {
                return (section, index, topics[index].Task);
            }
        }

        return (sections.Length, 0, null);
    }

    private readonly record struct TopicLink(string Value, string Title, (int Section, int Order, string? Task) Topic);
}

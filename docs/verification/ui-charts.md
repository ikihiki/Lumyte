# X/Y 折れ線チャートの初期検証

基準: main `36d4b29a`。Linux x64、.NET SDK 10.0.403 で実行した。
既存環境の DXC 共有ライブラリを `LD_LIBRARY_PATH` に指定し、通常の shader compilation を実行した。ビルドの検査や analyzer は無効化していない。

## 結果

- `dotnet test tests/UI/Lumyte.UI.Charts.Tests`：15 件成功、失敗・skip なし。
- `dotnet run --project samples/Lumyte.UI.Charts.Sample`：成功。幅 640 と 320 の Wrap 折り返し、共有 Signal の X 範囲変更、欠測、87 個の線描画命令と未変更 retained 描画の再利用を確認した。
- `dotnet test tests/Tools/Lumyte.Build.Tests --filter FullyQualifiedName~FeatureRetainsExactScenariosAsync`：16 件成功。追加した charts feature を含む既存シナリオの引数・対象対応を確認した。
- `markdownlint-cli2`：402 ファイルを検査し、指摘なし。

## 範囲

不変系列、X/Y 境界との交点、任意の点順序、垂直線と閉じた経路、負数・小数、二軸の独立変換、欠測、空と単独の点、無効な再構築、両軸の数値 overflow、Signal 更新、ゼロサイズと非操作型の Automation を CPU で検査した。
GPU の画素、実 Window、Browser、Windows、NativeAOT、負荷試験と全 solution の回帰試験は未実施。

自動目盛り、ラベル配置、hover、zoom 操作、範囲選択、間引き、データ取得はこの初期実装の対象外とする。

## Scene Viewport 接続

main f06549cb9 を統合。256 線分単位の Bounds 付きチャンクを Scene 所有 Viewport へ登録する。
カメラだけの X/Y pan、画面外除外、ノードと描画命令の同一性、複数 adapter の独立性を回帰テストで検査する。
倍率・サイズ・系列変更は全チャンクを再構築する。末尾差分更新、全点走査削減、GPU 転送量の計測は対象外。

接続後の検証: Charts テスト 17 件成功（失敗・skip なし）。通常の依存ビルド後に
`dotnet test tests/UI/Lumyte.UI.Charts.Tests --no-restore -p:BuildProjectReferences=false`
で最終テストを実行した。analyzer は無効化していない。既存 CPU サンプルも成功した。
UI IntegrationTests はビルド途中の規約違反で停止したため、成功実績には含めない。
GPU 画素検証、全 solution 回帰と負荷試験は未実施。

## 実行可能ドキュメントへの移行

正本を[チャートの利用ガイド](../features/ui/charts/line-chart.md)へ移した。
最初の折れ線、欠測と点順序、Wrapと共有Signalの3例を、既存のDrawing2D factory catalogへ登録した。
既存コンソール入口もMarkdown生成のRunAsyncを呼び、サンプルを二重管理しない。
説明構成はScottPlotのCookbookとChart.jsのLine Chartを参考にし、参照先を本文に記載した。

移行後の検証結果：

- Documentation.Tests：52件成功、失敗・skipなし。Markdown生成の3例、catalogからの生成・破棄、状態の独立性、サイトの新ルートを含む。
- コンソール入口：3例の検証に成功。
- WasmのpublishとDocFXサイト生成：成功、DocFXの警告・エラーなし。新ページは`/features/ui/charts/line-chart/`。
- Markdown lint：480ファイル、指摘なし。
- 静的公開チェック：363ファイル、57,340,920 bytesで許容範囲内。外部サイトへのデプロイは実施していない。
- Browser検証：Chrome／Xvfb／SwiftShader WebGPU、CSP有効で成功。従来のSignals・矩形・円に加え、チャート3例の実画素、MarkdownとDOMのコード一致、共有範囲の移動、折り返し後の下段の画素、独立した再起動、モバイル幅を検査した。
- チャートのブラウザー提示ではGPUCanvasContextのconfigure／acquireを検査し、Canvas2DとCPUへのreadbackは0件だった。

ブラウザー結果とスクリーンショットは`artifacts/documentation-browser-tests/`へ保存する。生成物はコミットしない。
実行カードと横並び・縦並びのチャートは目視でも確認した。
この検証は通常のUiSurface.Recordを使うブラウザープレビューの表示を対象とし、retained sceneのGPU転送量、実GPU性能、Windows・NativeAOTの動作保証には拡張しない。

## main 28919f5cb の統合

ドキュメント実行基盤の統一とCPU／GPU／Integrationのproject分離に合わせて競合を解消した。
チャート3例は単一Documentation.RunnerのNative／Browser構成へ登録し、旧ExamplesとCharts.Sampleのprojectは残さない。
チャートテストはCpuディレクトリーへ、文書のhostテストも新しいCpu構成へ移した。

- チャートCPUテスト：17件成功。
- Documentation.Testsのチャート関連テスト：7件成功。
- Runnerの3つのIDを`--verify`で個別に実行：すべて成功。
- Markdown lint：501ファイル、指摘なし。
- 競合マーカーなし。確認したsolution／project参照の欠落なし。
- Browser／GPU表示と全solutionの回帰検証は、この統合では再実施していない。

## CI・レビュー対応

CIの失敗は、公開済み成果物から実行する際の作業ディレクトリー依存のリンク検査と、チャート3例追加前のRunner件数を期待していた検査を修正した。
リンク検査は独立した一時fixtureで存在・不存在の両方を検査し、Runnerは65 IDとチャート3 IDを検査する。

レビューの数値・配置指摘には次で対応した。

- 大きな有限値の境界交点は、必要な線分だけ厳密な整数比で計算する。1e20／1e40の垂直・水平・斜め・逆順、範囲外と上端近傍を検査した。
- Sceneへ安全に射影できない場合は、通常描画と同じクリップ済み線分へ切り替える。pan、通常データへの復帰、極小範囲で倍率がoverflowする場合のリサイズ、X/Yサイズが大きく異なる場合も検査した。準備完了前にcache keyを公開しない。
- hosted bridgeでCameraTransform／ViewportTransform／FixedGeometryClipsにもplacementを反映し、window clipを固定クリップへ含める。

ローカル検証結果：

- チャートCPU：22件成功。
- Documentation CPU：67件成功。リンク2件はリポジトリー外の`/tmp`を作業ディレクトリーとするvstestでも成功。
- Documentation Integration：32件成功。
- hosted retained CPU：17件成功。
- WgpuHostedRetainedMatchesDirectPixelsAsync：1件成功、skipなし。GPUとIntegrationの両方を有効にし、移動・拡大・window clipのあるチャートを通常描画と画素単位で比較した。
- Markdown lint：501ファイル、指摘なし。

ローカルの対象検証とGitHubの全CIは区別する。Browserの対話画面と全solutionの再検証はローカルでは行っていない。

### 再レビューの追加対応

有限floatでも局所座標200000200が200000192へ丸められる場合があるため、各軸の表示寸法に対するfloatのspacingも検査する。
安全な精度を満たさないチャンクはクリップ済み記録へ切り替える。順方向・逆方向とpanで、右端がpixel 192ではなく200まで届くことを検査した。

線幅については、通常描画と数値fallbackの共通経路で線幅半分の余白まで中心線を残し、最後にbody矩形でstrokeを切り取る。
これにより、中心線が範囲外で線幅だけが領域内に重なる場合もraw retained描画と一致する。
公開のLineChartGeometry.Buildは線幅を持たない正規化済み中心線の契約を維持する。

追加対応後、チャートCPU26件、Documentation CPU67件とGPU画素比較1件（skipなし）を再実行して成功した。
GPU比較には非identityのhosted配置に加え、中心線が範囲外で線幅だけ重なるチャートも含めた。
Markdown lintは501ファイル、指摘なし。

## ScaleとPlotのUI合成

main `16a655513`を基点に、通常利用の`LineChart`／`ScatterChart`と、
高度な合成用の`ChartScale(...)[LinePlot(...), ScatterPlot(...)]`へ分離した。
具体的Chartが表示範囲を保持し、Scaleと対応するPlotを内部で構築する。
Scaleの子は同じ描画領域へ指定順に重なり、範囲の状態を持たない。
外側の軸・目盛り・ラベルは任意の`ChartAxes`で設定し、既存のtext layout providerを使う。

- Charts CPU：41件成功。重ね順、共通範囲、軸書式・余白、固定マーカー径、無効な更新からの回復を含む。
- Documentation CPU：67件成功。既存の欠測サンプルを線と点の合成へ変更し、3線分と5マーカーを検査した。
- Documentation Integration：32件成功。
- Hosted retained CPU：17件成功。
- Hosted retainedと通常描画のWgpu画素比較：1件成功、skipなし。
  既存の線・stroke境界のフレームに、半透明の線と点を重ねるフレームを追加した。
  ホストの移動・非等方拡大・window clipを含む。
- Markdown lint：508ファイル、指摘なし。

軸は等間隔の線形目盛りと固定余白であり、nice ticks・ラベル衝突回避・自動余白は未対応。
散布図は論理単位のマーカーを使い、変更なしの記録を再利用する。
範囲・サイズ・系列・マーカー寸法の変更では可視マーカーを再記録する。
既存の折れ線チャンクのpan時の命令再利用は維持する。
Browserの実表示、全solution、Windows、NativeAOTと負荷測定はこの変更では再実施していない。

## 自動目盛り・測定余白・凡例

`ChartTicks.Create`は1・2・5×10の累乗の刻みを選ぶ。表示範囲は変更せず、
有限な目盛りを有限回で生成する。極端な範囲のfallback、負数、非正規化数、大きな原点を検査した。
`ChartAxes`の`intervals`は目標数で、`automaticTicks: false`は従来の等分を維持する。

Scaleはラベルのadvance幅・高さを測定して余白を求め、同じ軸で4論理単位の間隔を
確保できないラベルを非表示にする。目盛り線は残す。Plotの座標系は共通のままにする。
`ChartLegend`は系列名と線／点の記号を幅に応じて折り返す。
通常Chartでは`legend: new ChartLegendOptions(labelProvider)`で組み込み、既存Flexで凡例の高さを差し引く。

- Charts CPU：55件成功。
- Documentation CPU：67件成功。
- Documentation Integration：32件成功。
- Hosted retained CPU：17件成功。
- Hosted retained／通常描画のWgpu画素比較：1件成功。
  自動目盛り・凡例を有効にしたフレームを追加した。
  テスト用の文字レイアウトは有色の矩形であり、実フォントの文字品質検証ではない。
- 合計172件成功、失敗・skipなし。shader compilationとanalyzerは有効のまま実行した。

ラベルの回転・改行・最適な配置探索、凡例の系列切替、hover・zoom操作は追加していない。
Browser実表示、実フォントの見た目、全solution CIと他OSは今回再検証していない。

## 観測点のInspectionとポインター在席

main `15ff7896a`を基点に、通常の`LineChart`／`ScatterChart`へ任意の
`ChartInspection`を追加した。具体的Chartが選択状態を管理する。
指定した論理距離内の観測点にクロスヘア・マーカー・書式付きTooltipを表示する。
線分上の補間値ではない。同距離では後から重なる系列・点を優先する。
focus中は矢印・Home・Endで入力順の点を移動し、Escapeで解除する。
欠測・範囲外の点は対象にしない。

mouseの在席通知は明示的opt-inで通常の入力配送から分離した。
ネイティブ対象間の移動・対象外への移動・デバイス切断でも退出を通知し、
押下系列・captureを在席解除だけで取り消さない。
オーバーレイの再記録を系列のgeometryから分離し、hoverで系列を再構築しない。

- UI CPU：508件成功。既存profiling契約を含む。
- Charts CPU：64件成功。複数ポインターの退出順も含む。
- Application CPU：132件成功。Hosted retained CPU17件を含む。
- Documentation CPU：67件成功。
- Documentation Integration：32件成功。
- Hosted retained／通常描画のWgpu画素比較：1件成功、skipなし。
  Inspection表示と選択の維持を比較した。
- 実フォント（DejaVu Sans）を使ったGPUプレビューも生成し、
  クロスヘアと観測値Tooltipの表示を目視確認した。

点探索はO(n)で、空間索引・大量データ性能の保証は追加していない。
高度なScale／Plot合成のInspection公開API、補間、zoom／pan、範囲選択、
チャート間カーソル同期は今回の対象外。Browser実表示・他OS・NativeAOT・
全solution CIは再検証していない。

今回の独立したテスト群は合計804件成功、失敗・skipなし。
Markdown lintは508ファイルで指摘なし。

## 新しい文書構成への対応

main `a368aa139`の文書再編を取り込んだ。
部品見本を`components/line-chart.md`、欠測・範囲共有・Scale合成の説明を
`charts/line-chart.md`へ分け、既存の実行IDを維持した。
軸と凡例、観測点の値表示の独立したカードを追加し、一覧から案内する。
古い未実装一覧とキーボード非対応の説明を実装に合わせて修正した。

- Documentation CPU：165件成功。新しいカードの生成コードとクリック後の描画増加を含む。
- Documentation Integration：32件成功。全172実行IDと追加カードの種類を検査した。
- Markdown lint：574ファイル、指摘なし。
- DocFX：153ページ生成、警告・エラーなし。追加カードとAPIのHTML出力も確認した。

サイト生成は既存の公開済みWasm成果物を参照したHTML生成の検証であり、
新しいカードのBrowser実表示・入力・画像取得は今回再検証していない。

## UIリファレンスへのチャート掲載

main `bc3748197`のリファレンス構成を取り込み、`charts/reference.md`を追加した。
API索引とリファレンス目次、既存の見本・ガイドから案内する。
LineChart／ScatterChart、Scale／Plot、凡例、データ・範囲・軸・選択状態について、
実装と照合した型・既定値・入力制約・所有関係・キー操作と定義へのリンクを記載した。

- Documentation CPU：186件成功、失敗・skipなし。
- Documentation Integration：32件成功、失敗・skipなし。mainの追加例と既存のチャート例のIDを維持した全193件を照合した。
- Markdown lint：584ファイル、指摘なし。
- DocFX：162ページ生成、警告・エラーなし。新ページ・索引のHTMLと、参照先ファイルの存在を確認した。

HTML生成は既存Wasm成果物を参照した。今回はリファレンスの文章・導線の追加であり、
Browserの実表示・新しい操作の録画は再実施していない。

## 部品別リファレンスの統一

「部品：チャート」にLineChart、ScatterChart、ChartScale、LinePlot、ScatterPlot、
ChartLegendをまとめた。既存LineChartの実行IDを維持し、残り5部品には個別ページ・
独立した実行例・Playground・既定値と制約・操作と関連リンクを追加した。
Plotの例は直接の親としてScaleを含み、単独動作するという誤解を避ける。
カタログの模式図、API索引、共通の実行例登録とサンプル一覧も更新した。

- Documentation CPU：197件成功、失敗・skipなし。
- Documentation Integration：33件成功、失敗・skipなし。205実行IDと追加5例を照合した。
- 公開契約のNodeテスト：33件成功。チャート6部品の分類・索引・カタログ登録も検査する。
- DocFX：179ページ生成、警告・エラーなし。
- 実Wasmを再publishし、CSP有効のChrome／SwiftShaderで全Browser検証が成功した。
  49部品のPlayground、128初期プレビューの取得、入力・再起動・資源解放を含む。
  新しい5部品の初期画像も目視確認した。

## X/Y独立のzoom／pan

main `bff6af6eb`を基点に、通常のLineChart／ScatterChartへ任意のChartNavigationを追加した。
Navigationの既定はnull。panAxes／zoomAxesを独立指定し、プロット内でマウスdragとwheelを扱う。
具体的Chartが操作後の範囲を所有し、OnViewportChangedで外部Signalへ同期できる。
異なる明示範囲は優先し、同値の設定を再生成する宣言更新やSignalへの通知のechoではdragを維持する。

- Charts CPU：80件成功。軸マスク、zoom基準点、captureと取消、制御されたdrag、軸・凡例の除外、極端な範囲、pan時のScene命令再利用を含む。
- Documentation CPU：198件成功。入力再生例のzoom・drag・範囲復帰を検査した。
- Documentation Integration：33件成功。206実行IDを照合した。
- Wgpuの通常／hosted retained画素比較：1件成功、skipなし。折れ線・散布図それぞれのzoom／panフレームを追加した。
  GPU検証はLUMYTE_GRAPHICS_GPU_TESTSとLUMYTE_GRAPHICS_INTEGRATION_TESTSを明示的に有効化して実行した。
- 公開契約のNodeテスト：42件成功。Markdown lint：601ファイル、指摘なし。
- 実Wasmを再publishし、DocFXは179ページを警告・エラーなしで生成した。
- Chrome／SwiftShaderのBrowser検証が成功。49 Playgroundと129初期画像を取得し、追加例の4段階の状態変化と実描画を確認した。
  このカードは固定入力の再生であり、ブラウザーのwheel／押下・解放イベントを拡張したものではない。

Browser検証後に操作設定を値で比較する再評価耐性を補強し、Charts CPU80件を再実行して成功した。
マウス以外のpan、pinch、キーによる範囲操作、Scale単独へのNavigation公開は対象外。
Windows・NativeAOT・全solution CIと負荷測定は今回再実施していない。

## Touch panと2本指pinch

Navigation指定のLineChart／ScatterChartにTouchの1本指panと2本指pinchを追加した。
接点の距離比でzoomし、中心移動には独立したpanAxesを使う。
接点が増減する際は現在の範囲から基準を取り直す。Cancelとフォーカス喪失で全Touch captureを解除し、
追加接点は既存gestureへ参加させない。親ScrollViewよりChartのgestureを優先する。

- Charts CPU：89件成功。pinch、残った指でのpan、軸マスク、同一点の接点、追加接点、取消、フォーカス喪失、Signalへのechoと親ScrollViewの調停を含む。
- Documentation CPU：198件成功。Integration：33件成功。
- Hosted retained／通常描画のWgpu画素比較：1件成功、skipなし。両ChartのTouch pinchと、片指解放後のpan・Cancelを追加した。
- .NETの独立テストは計321件成功。公開契約のNodeテスト42件、Markdown lint601ファイルも成功した。
- Wasmを再publishしてDocFX179ページを警告・エラーなしで生成し、CSP有効のChrome／SwiftShaderでBrowser回帰検証が成功した。

mainのUiVideoRecording APIで実Wgpu描画を録画した。Touch入力はUI実行ループへ注入し、接点を丸で表示した。
両Chartの1本指pan、2本指pinchの拡大・縮小、片指の解放とpan継続、Cancelを含む。
WebM/VP8、960×720、22.666秒、49取得画像・680出力フレーム。動画は依頼者のスレッドへ添付済み。
これは実機の指操作や実タッチパネルの検証ではない。Browser回帰検証もタッチパネルの代替ではない。
Penのpan、回転gesture、キーによる範囲操作、他OS・NativeAOT・全solution CIは今回検証していない。

## Navigationガイドの補足

`charts/navigation.md`を追加し、有効化、マウス・Touch操作、X/Y軸の独立指定、状態の所有、
Signal同期とリセット、Inspectionとの違いと制約を説明した。
部品ページの説明を本文へ移し、プロパティ一覧・API索引・目次から案内する。

- 公開契約Nodeテスト：43件成功。ガイドの登録・導線・説明対象を回帰検査する。
- Markdown lint：602ファイル、指摘なし。
- DocFX：180ページ生成、警告・エラーなし。生成HTML・部品からのリンクと参照元ファイルを確認した。
- 既存の実行例・検証C#ブロックは変更していない。実行IDの追加・変更はない。

今回は文章と導線の更新であり、既存Wasmを参照してHTMLを生成した。
新しい静的説明コードを実行例として追加したわけではなく、Browserや.NET実行テストの再実行は行っていない。

## Playgroundの設定自動展開と実入力

`ControlsGenerator`は部品名や`ChartNavigation`の登録表を持たず、設定型のコンストラクターと公開プロパティから子Controlsを生成する。
対象は公開・トップレベル・非ジェネリックのrecord classで、単一の公開コンストラクターの引数をすべて省略でき、
bool・数値・enum・非nullable文字列の引数が同型の公開get／initプロパティに一対一で対応するものに限定した。
依存provider・delegate・再帰的な設定・曖昧な対応・必須引数を持つ型は読み取り専用を維持する。
nullable設定はnullと有効状態を切り替え、子値・既定値・コピー用C#の生成にも同じメタデータを使う。

`DrawingExample2D.Dispatch`から`UiPreview`の実`UiSurface`へPointer ID／Device／Phase、Wheel、Key、FocusLostを配送する。
ブラウザーのcaptureとCancelを扱い、ControlsのSignalと範囲変更の観測値は分離する。
JSでチャートのzoomやpanを再実装していない。「表示範囲を戻す」は現在のControlsを保ってプレビューを再生成する。

- CPUテスト204件、Runner統合テスト33件、Nodeの公開契約・コード再構成テスト46件とCIワークフローのunittest 6件が成功した。
- Browser向けWasm公開ビルドと、DocFXの180ページ生成・リンク検査が成功した。
- チャート単独Browser検証で、両チャートの自動Controls、X軸制限、マウスpan／wheel、2接点pinch、設定保持リセットと全体リセットを確認した。
- BrowserのTouchはChromeの入力経路から注入しており、物理Touchデバイスの検証ではない。
- 最終Wasm公開ビルドを使う全体Browser検証もCSP有効で成功し、既存部品・キー入力・独立再起動・破棄とチャートの実入力を通して確認した。

## main統合と競合箇所の分離

main `9ff9b9c43`の描画・文字Playgroundとアニメーション機能を保持して統合した。
繰り返し競合する中央ファイルへの追記は、以下の形に分離した。

- 実入力のDOM処理は`playground-input.js`、値とC#コードの再構成は`playground-values.js`に置く。描画用の`Owner = Drawing`の置換も維持する。
- `playground-*.js`／`playground-*.css`を自動で埋め込み・出力し、新しいモジュールを追加するたびの中央アセット一覧編集を不要にする。
- `DrawingExample2D`は入力機能をpartialで付加し、共有コンストラクターの末尾へ引数を追加しない。mainのtimeline／texture引数と所有権をそのまま保つ。
- Controlsのイベント観測とBrowser入力exportは専用partialへ移し、描画の状態取得や再生処理と分ける。
- Runnerのサンプル一覧は固定件数ではなく、生成カタログとの一致・空でないこと・重複しないことで検証する。
- Nodeテストをワイルドカードで収集し、テスト追加時の共通CIリスト編集を不要にする。

統合後の検証はCPU 254件、Runner統合33件、Node 50件、CI構成6件が成功した。
Markdown lintは655ファイルで指摘なし。Wasm公開ビルドとDocFXの233ページ生成・リンク検査も成功した。
CSP有効の全体Browser検証では、49件のUIと31件の描画Playground、アニメーションの再生操作、
チャートのpan／wheel／Touch pinchとリセットを確認した。31件の描画PlaygroundはWebGPUなしのコード編集も確認した。

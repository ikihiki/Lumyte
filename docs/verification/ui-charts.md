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

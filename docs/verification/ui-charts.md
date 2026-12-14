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

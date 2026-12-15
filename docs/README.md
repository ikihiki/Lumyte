# Lumyteドキュメント

## 機能を学ぶ・実行する

機能ページに、説明・実行するC#・期待結果をまとめます。

- [Signals：概要と5つの入門レッスン](features/signals/README.md)
- [UI：X/Y折れ線チャート](features/ui/charts/line-chart.md)
- [2D描画：矩形と円の独立した実行例](features/graphics/drawing2d/shapes.md)
- [全サンプルの一覧と実行ID](samples.md)
- [単一プロジェクトでの実行方法](../samples/README.md)

サイト生成は.NETで実行します。Signalsと2Dのページは、実行ボタンからC#／Wasmの独立した対話例を起動できます。
SignalsのプレビューにWebGPUは不要です。2DのプレビューにはWebGPU対応ブラウザーが必要です。GitHub上では通常のMarkdownとしてコードを読めます。

## 開発・設計

- [Cloudflare Pagesのプレビュー公開設定](site/cloudflare-pages.md)
- [開発環境](development-environment.md)
- [テスト分類と実行手順](../tests/README.md)
- [ドキュメント内コードの生成・検証](../tools/markdown/README.md#実行可能なmarkdown)
- [設計判断の書き方](adr/0001-adr-writing-policy.md)
- [リポジトリ構成](adr/0002-repository-layout.md)

機能ページは使い方、APIリファレンスは型・メンバー、ADRは設計理由を扱います。
既存文書の一括移動や、内容のない分類フォルダーの作成は行いません。

# Lumyteドキュメント

LumyteはC#を中心としたゲームエンジンです。UI、2D描画、入力、音声などを組み合わせてアプリケーションを構築できます。

## ここから始める

- **[利用ガイド](guides.md)** 機能別に説明とC#の利用例を読む。
- **[サンプル一覧](samples.md)** その場で動かせる例と、手元の環境が必要な例を探す。
- **[開発](development.md)** 開発環境を用意し、ビルド・テストを実行する。
- **[設計](design.md)** 構成と設計判断の背景を調べる。

## UIを作る

[クイックスタート](features/ui/getting-started.md) ／ [設定画面を作る](features/ui/tutorial.md) ／ [完成例を選ぶ](features/ui/showcase.md) ／ [部品の見本一覧](features/ui/components.md) ／ [レシピ集](features/ui/recipes.md) ／ [トラブルシューティング](features/ui/troubleshooting.md)

## ブラウザーで試す

- [Signals入門](features/signals/README.md)：値・導出・購読・Batch・寿命を5つの対話例で学ぶ。WebGPUは不要です。
- [2Dの基本図形](features/graphics/drawing2d/shapes.md)：矩形と円を描画する。WebGPU対応ブラウザーが必要です。
- [最初のボタン](features/ui/getting-started.md)：押すと色が変わるボタンを作り、[並べ方](features/ui/layout.md)と[部品の再利用](features/ui/functions.md)に進む。

実行ボタンがある例は、押したときだけC#／Wasmのプレビューを起動します。
GitHubでも同じMarkdownとコードを読めます。手元で実行する場合は[サンプルの実行方法](../samples/README.md)を参照してください。

## 文書の役割

利用ガイドは使い方、各プロジェクトのREADMEとXMLコメントはAPIの詳細、ADRは設計理由を扱います。
サイト内に掲載していない文書へのリンクは、ビルド対象コミットのGitHubへ移動します。

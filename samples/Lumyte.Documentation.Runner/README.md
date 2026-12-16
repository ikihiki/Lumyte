# ドキュメントのサンプル実行

Markdownを正本とするサンプルを、一つのプロジェクトからIDで実行します。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -- --list
dotnet run --project samples/Lumyte.Documentation.Runner -- --id 'features/animation/README.md#timeline'
```

本文と補助型はSource Generatorでコンパイルします。実行時の反射、旧サンプルの起動、IDごとの別プロジェクト生成は行いません。
不明なIDは終了コード1で失敗します。サンプルの失敗も成功へ変換しません。

[サンプル一覧](../../docs/samples.md)から、WebGPU不要のプレビュー、WebGPUを使うUI・描画、専用のブラウザー画面を選べます。
同じ文書にプレビューと手元での検証例がある場合、`#` より後ろのIDで区別します。
たとえば `features/ui/layout.md#columns` はプレビュー、`features/ui/layout.md#workflow` は手元の検証例です。
[サイトの生成方法](../../tools/docs/README.md)では、共通のWasmをビルドしてMarkdownと一緒に配信する方法を説明しています。

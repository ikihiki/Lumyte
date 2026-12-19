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

## 全コンポーネントの実描画ギャラリー

Browser publish の `wwwroot/component-gallery.html?theme=light`（または `dark`）は、
カタログの標準57部品＋MapViewを並べる。カードを選ぶと、同じコンパイル済みC# Playgroundを
一つだけ起動し、ポインター・ホイール・主要キーを渡す。部品はHTMLやSVGで再実装しない。
テーマは生成時に各UiSurfaceへ捕捉し、別テーマのセッションへ漏らさない。
ギャラリー専用factoryでは、標準部品のstyle引数と標準背景の置換スロットを外し、
テーマの標準レシピを使用する。通常のPlaygroundとアプリの個別指定は変更しない。
ギャラリー内の装飾RectangleはテーマのRaised／Selection、Rectangle部品そのものはPrimaryを使う。
画像の実画素とチャートの系列色は引き続き元のデータを使う。Imageは準備済みテクスチャを渡して実画素を表示する。

実描画のサムネイルと一枚の一覧画像は、publish後に以下で生成する。

```sh
npm ci --ignore-scripts --prefix tools/docs/browser-tests
node tools/docs/browser-tests/capture-component-gallery.mjs artifacts/component-gallery-browser/wwwroot artifacts/real-component-gallery
```

撮影処理はカタログと58キーの一致を照合し、実Wasmを一種類ずつ開く。
Renderer2D／WebGPUの描画結果をChromeのcompositorで撮影し、画像や模式図への代替はしない。
MapViewは既存のC#ベクター経路を使う。WebViewは未接続の配置見本で、CEF内のページ描画ではない。
どれか一つの実行や撮影が失敗したら処理は失敗とし、未検証の画像で埋めない。
撮影したPNGとevidence.jsonは生成物であり、ソースへコミットしない。

### 全58部品の状態監査

撮影コマンドへ `--audit` を付けると、初期画像の確認だけでなく、
生成器で識別した実Elementの型・ロール・有限な描画座標、
isEnabled／isVisibleの実要素への反映を全UI部品で検査する。
該当する部品では選択・値・ホバー・押下・入力フォーカスも撮影する。
入力欄系は実Elementの文字領域を読み、内側余白と一行中央／複数行上揃えを検査する。
MapViewはオフラインのC#ベクター見本として別扱いにする。

```sh
node tools/docs/browser-tests/capture-component-gallery.mjs artifacts/component-gallery-browser/wwwroot artifacts/component-gallery-audit --audit
```

`audit.json`／`audit.md` は58種類を一件ずつ記録し、状態画像を `states/` に保存する。
入力欄7種の拡大一覧は `input-components-light.png`／`input-components-dark.png` へ保存する。
WebViewのCEF実ページ、オンラインタイル、OS入力ホスト／IMEをこの検査で確認済みとしない。
検査用のtestIdと診断はギャラリー専用factoryへ限定し、通常のPlaygroundやアプリの宣言へ追加しない。

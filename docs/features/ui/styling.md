# UI：文字・色・余白の整え方

[保存ボタン](components/button.md)の背景とラベルを分けて考えます。アイコンや文字を置く領域と、押せる領域は別に決められます。

## 色と枠

`SRgba<float>` は赤・緑・青・不透明度を0から1で受け取ります。`new SRgba<float>(0.1f, 0.36f, 0.65f, 1)` は不透明な青です。
[送信ボタン](concepts/state.md#example-send-once)のように、操作できないことは色だけでなく `isEnabled` と文言でも伝えます。

- 背景は `Button.Background()` に [Rectangle](components/rectangle.md) を置きます。
- 枠には `Border.Stroke(color, 1)`、内側の余白には `Padding.All(12)`、中央揃えには `Align.Center()` を使います。
- `with: [Border.Stroke(color, 1), Padding.All(12)]` は外側に枠を描き、その内側に余白を取ります。指定順を入れ替えると枠の位置も変わります。

## 文字を用意する

プレビューの `UiPreview.WithText` はドキュメント専用です。ラベル向けに一部の文字だけを収録した Noto Sans CJK JP 由来のフォント（Lumyte Labels、[SIL OFL 1.1](../../../samples/Lumyte.Documentation.Runner/Assets/ui-preview/OFL.txt)）を使い、暗い背景に明るい文字を描きます。任意の文字を入力するアプリには、対象言語を収録したフォントを用意します。

実アプリでの準備は次のとおりです。これは白い背景に標準の黒い文字を置く場合の抜粋です。`args[0]` にフォントのパスを渡し、`engine` のスコープ内でアプリを実行します。

```csharp
using Lumyte.UI;
using Lumyte.Graphics.Text.Parley;
using Lumyte.UI.Media.Parley;
using static Lumyte.UI.Compose;

using var engine = new ParleyTextEngine2D();
using var file = File.OpenRead(args[0]);
var family = engine.AddFont(file);
var font = new ParleyTextLayoutProvider(engine, new() { FontFamily = family, FontSize = 16 });
var title = Text(value: "設定", layoutProvider: font);
```

[実際に動かす手順](media.md) ／ [プレビューの文字色と破棄処理](../../../samples/Lumyte.Documentation.Runner/Host/Shared/UiPreview.cs) ／ [文字描画と代替フォント](../graphics/text-browser.md)

## 入力の違いを確認する

操作の名前は `automationName`、自動テストの識別子は `testId` に分けます。名前を付けるだけで OS の読み上げ対応が保証されるわけではありません。
ページ内の図形プレビューではクリック操作を中心に試します。実際のフォーカス移動とキー入力は [専用ホスト](browser.md) でも確認します。

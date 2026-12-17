# UI：文字・色・余白の整え方

[保存ボタン](components/button.md)の背景とラベルを分けて考えます。アイコンや文字を置く領域と、押せる領域は別に決められます。

## 色と枠

`SRgba<float>` は赤・緑・青・不透明度を0から1で受け取ります。`new SRgba<float>(0.1f, 0.36f, 0.65f, 1)` は不透明な青です。
[送信ボタン](concepts/state.md#example-send-once)のように、操作できないことは色だけでなく `isEnabled` と文言でも伝えます。

- 背景は `Button.Background()` に [Rectangle](components/rectangle.md) を置きます。
- 枠には `Border.Stroke(color, 1)`、内側の余白には `Padding.All(12)`、中央揃えには `Align.Center()` を使います。
- `with: [Border.Stroke(color, 1), Padding.All(12)]` は外側に枠を描き、その内側に余白を取ります。指定順を入れ替えると枠の位置も変わります。

## フォントを親から継承する

Textごとの `layoutProvider` 引数は廃止しました。`Font(font)[...]` で親に文字サービスを一度提供すると、配下のTextへ継承されます。内側のFontで部分的に上書きできます。スコープは表示ノードを追加しません。

フォントの登録と資源の破棄はアプリが担当します。テーマは色や部品の外観を持ち、フォントエンジンの所有権は持ちません。

```csharp
using Lumyte.UI;
using Lumyte.Graphics.Text.Parley;
using Lumyte.UI.Media.Parley;
using static Lumyte.UI.Compose;

using var engine = new ParleyTextEngine2D();
using var file = File.OpenRead(args[0]);
var family = engine.AddFont(file);
var font = new ParleyTextLayoutProvider(engine, new() { FontFamily = family, FontSize = 16 });
var root = Font(font)[Stack()[
    Text(value: "設定"),
    Text(value: "通知")]];
```

内側の `Font(otherFont)[Text(value: "見出し")]` はその部分だけを上書きします。別Surfaceへは明示的に提供します。フォントの交換は新しいスコープ宣言を採用して行い、既存TextのElementを保持して再レイアウトします。表示用Textに文字サービスがなければ、接続時にエラーになります。

TextBox・NumericBox・ImeCandidateViewは編集用の `EditorFont(editor)[...]` を継承します。`UseTextInput` に登録した編集サービスはアプリのウィンドウルートへ自動的に提供されるため、通常は各入力部品への指定も不要です。表示と編集は必要なレイアウト契約が異なるため、サービスを型で分けています。

プレビューの `UiPreview.WithText` はドキュメント専用の限定フォントを使います。実アプリには対象言語を収録したフォントを用意してください。

[文字描画と代替フォント](../graphics/text-browser.md) ／ [編集用文字サービス](text-editing.md)

## 入力の違いを確認する

操作の名前は `automationName`、自動テストの識別子は `testId` に分けます。名前を付けるだけで OS の読み上げ対応が保証されるわけではありません。
ページ内の図形プレビューではクリック操作を中心に試します。実際のフォーカス移動とキー入力は [専用ホスト](browser.md) でも確認します。

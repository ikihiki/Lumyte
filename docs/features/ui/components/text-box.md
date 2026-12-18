# UI：テキストボックス（TextBox）

ユーザーが編集できる文字列を扱います。

## Playground

`text` で入力欄に表示する文字を変えられます。

文字は Controls に入力してください。実際のキーボード入力にはアプリの入力ホストが必要です。

## 基本の使い方

`TextBox(text: initial, onTextChanged: SaveEdit)` の文字サービスと入力セッションはホストが供給します。Windows の IME を使う例はローカル実行です。

[実装と検証手順](../text-editing.md)。

## バリエーションを試す

[表示専用の文字](text.md)と違い、読み取り専用の入力欄には `isReadOnly: true` を指定します。入力ホストでは同じ文字列を編集できる場合と並べ、キー入力による変更を受け付けるか比較します。

## 状態とイベント

確定したテキストと `onCompositionChanged` による変換中の表示を分けて管理します。

## テーマ・スタイルのリファレンス

`TextBoxStyle.ThemeKey` をThemeまたはUiStyleへ登録できます。nullのプロパティは継承し、部品の `style:` が最後に重なります。

| プロパティ | 型・制約 | 既定値 |
| --- | --- | --- |
| `SelectionBackground` | `SRgba<float>?`、各成分0〜1 | `PrimaryのRGB・α0.35` |
| `CaretColor` | `SRgba<float>?`、各成分0〜1 | `Colors.OnSurface` |
| `CompositionUnderlineColor` | `SRgba<float>?`、各成分0〜1 | `Colors.OnSurface` |

NumericBoxも同じTextBoxStyle.ThemeKeyとstyle引数を使います。文字色・フォントはTypographyとUiStyle.Text、背景の構造はBackgroundスロットで指定します。

状態色は無効→pressed→hover→通常の順で選びます。該当する状態プロパティのない部品には、その状態色はありません。

[テーマの定義と優先順位](../styling/theme.md) ／ [部品別対応一覧](../styling/reference.md)

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `text` | 空文字 | 初期文字列 |
| `isReadOnly` | false | 読み取り専用 |

## キーボードとアクセシビリティ

Tab で移動できることと、変換中に Enter を押してもフォームを送信しないことを確認します。

## 注意点

表示専用 Text のプロバイダーではカーソル位置を計算できません。

## 関連項目

[Text](text.md) ／ [NumericBox](numeric-box.md) ／ [ImeCandidateView](ime-candidate-view.md) ／ [使い方を組み合わせる](../text-editing.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.TextEditing` の TextBox 定義](../../../../src/UI/Lumyte.UI.TextEditing/Compose.TextBox.cs)

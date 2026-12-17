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

- **テーマ経由の設定**：文字設定のみ。
- **継承と適用範囲**：`Typography.Body` と `UiStyle.Text` の `FontFamily`・`FontSize`・`FontWeight`・`Italic`・`LineHeight`・`LetterSpacing` を継承します。
- **個別指定・制限**：背景は `TextBox.Background()[...]`、余白・枠は `with` で指定します。文字・選択範囲・カーソル用の配色を一括登録する専用ThemeKeyはありません。文字設定だけの変更では、同じ編集Elementのfocus・文書・変換状態を維持します。

[テーマとStyleの基本](../styling.md) ／ [部品別対応一覧](../styling/reference.md) ／ [文字設定の全項目](../styling/typography.md)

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

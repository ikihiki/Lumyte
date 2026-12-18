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

`TextBoxStyle.ThemeKey` をThemeまたはUiStyleへ登録できます。個別指定は `style: new TextBoxStyle { ... }` です。nullのプロパティは継承し、部品の `style:` が最後に重なります。

| プロパティ | 型・制約 | 未指定時の標準解決値 | 役割・適用先 |
| --- | --- | --- | --- |
| `SelectionBackground` | `SRgba<float>?`、各成分0〜1 | `PrimaryのRGB・α0.35` | 文字選択範囲の背景色 |
| `CaretColor` | `SRgba<float>?`、各成分0〜1 | `Colors.OnSurface` | キャレットの色 |
| `CompositionUnderlineColor` | `SRgba<float>?`、各成分0〜1 | `Colors.OnSurface` | IME変換中の下線色 |

NumericBoxも同じTextBoxStyle.ThemeKeyとstyle引数を使います。文字色・フォントはTypographyとUiStyle.Text、背景の構造はBackgroundスロットで指定します。

[テーマの定義と優先順位](../styling/theme.md) ／ [部品別対応一覧](../styling/reference.md)

### 継承する文字設定

テーマの `Typography.Body` → 外側から内側の `UiStyle.Text` の順に解決します。

| プロパティ | 型・制約 | 未指定時の標準解決値 | 役割・適用先 |
| --- | --- | --- | --- |
| `Foreground` | `SRgba<float>?`、文字色、有限、各成分0〜1 | Colors.OnSurface | 文字の描画色 |
| `FontFamily` | `string?`、登録済みファミリー名、指定時は空文字・空白のみ不可 | null：hostの選択 | ホスト登録済みの書体を選択 |
| `FontSize` | `float?`、論理emサイズ、有限、0より大きい | 16 | 文字サイズと計測 |
| `FontWeight` | `float?`、有限、1〜1000 | 400 | 書体の太さ |
| `Italic` | `bool?`、true／false／継承 | false | 斜体の選択 |
| `LineHeight` | `float?`、行高倍率、有限、0より大きい | 1.2 | 行間と文字配置 |
| `LetterSpacing` | `float?`、符号付き論理単位、有限、絶対値1024以下 | 0 | 文字間隔 |

表の値は未指定のまま解決した場合のフォールバックです。Styleオブジェクトの初期値は各項目とも `null`（継承）で、明示した0・透明色は継承ではありません。部品Styleはテーマ → 外側Style → 内側Style → 個別指定の順に重ねます。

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

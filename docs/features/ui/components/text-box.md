# UI：テキストボックス（TextBox）

ユーザーが編集できる文字列を扱います。

## Playground

`text` で入力欄に表示する文字を変えられます。

プレビューの文字をタップするとカレットが移動し、ドラッグすると範囲を選択できます。文字の変更は Controls から行えます。実際のキーボード入力やソフトウェアキーボードにはアプリの入力ホストが必要です。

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
| `SelectionBackground` | `SRgba<float>?`、各成分0〜1 | StandardAppearance.Selection | 文字選択範囲の背景色 |
| `SelectionBackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `SelectionBackground` を供給する参照。解決後は同じ制約を適用 |
| `CaretColor` | `SRgba<float>?`、各成分0〜1 | Colors.Primary | キャレットの色 |
| `CaretColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `CaretColor` を供給する参照。解決後は同じ制約を適用 |
| `CompositionUnderlineColor` | `SRgba<float>?`、各成分0〜1 | Colors.Primary | IME変換中の下線色 |
| `CompositionUnderlineColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `CompositionUnderlineColor` を供給する参照。解決後は同じ制約を適用 |
| `Background` | `SRgba<float>?`、各成分0〜1 | StandardAppearance.Raised | 文字領域の背面に描く通常背景 |
| `BackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `Background` を供給する参照。解決後は同じ制約を適用 |
| `DisabledBackground` | `SRgba<float>?`、各成分0〜1 | Colors.DisabledSurface | 無効時の背景 |
| `DisabledBackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `DisabledBackground` を供給する参照。解決後は同じ制約を適用 |
| `BorderColor` | `SRgba<float>?`、各成分0〜1 | Colors.Outline | 通常時の内側枠の色 |
| `BorderColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `BorderColor` を供給する参照。解決後は同じ制約を適用 |
| `FocusBorderColor` | `SRgba<float>?`、各成分0〜1 | Colors.Primary | フォーカス時の内側枠の色 |
| `FocusBorderColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `FocusBorderColor` を供給する参照。解決後は同じ制約を適用 |
| `CornerRadius` | `float?`、有限・非負 | 4 | 背景と内側枠の角丸 |
| `CornerRadiusToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `CornerRadius` を供給する参照。解決後は同じ制約を適用 |
| `BorderWidth` | `float?`、有限・非負 | 1 | 内側枠の太さ |
| `BorderWidthToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `BorderWidth` を供給する参照。解決後は同じ制約を適用 |
| `ContentPaddingHorizontal` | `float?`、有限・非負 | 10 | 外枠から文字領域までの左右余白 |
| `ContentPaddingHorizontalToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `ContentPaddingHorizontal` を供給する参照。解決後は同じ制約を適用 |
| `ContentPaddingVertical` | `float?`、有限・非負 | 6 | 外枠から文字領域までの上下余白。一行入力は高さに応じて縮小 |
| `ContentPaddingVerticalToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `ContentPaddingVertical` を供給する参照。解決後は同じ制約を適用 |
| `CenterSingleLine` | `bool?`、true／false／継承 | true（TextAreaを除く） | 一行の上下中央揃え。TextAreaは上揃え |
| `CenterSingleLineToken` | `ThemeToken<bool>?` | `null`（参照指定なし） | `CenterSingleLine` を供給する参照。解決後は同じ制約を適用 |

入力欄系は同じTextBoxStyle.ThemeKeyとstyle引数を共有します。文字色・フォントはTypographyとUiStyle.Textを参照します。Backgroundスロットを明示すると標準の背景・枠を置き換えますが、文字領域の余白・揃えは維持されます。

テーマを指定しなくてもStandardThemes.Lightの背景と枠、角丸4、左右10・上下6の余白、一行の上下中央揃えが適用されます。明示的なStyleと背景置換スロットは優先されます。旧外観はLegacyThemesで選択できます。TextAreaは複数行の上揃えを維持します。

[テーマの定義と優先順位](../styling/theme.md) ／ [部品別対応一覧](../styling/reference.md)

### 継承する文字設定

テーマの `Typography.Body` → 外側から内側の `UiStyle.Text` の順に解決します。

| プロパティ | 型・制約 | 未指定時の標準解決値 | 役割・適用先 |
| --- | --- | --- | --- |
| `Foreground` | `SRgba<float>?`、文字色、有限、各成分0〜1 | Colors.OnSurface | 文字の描画色 |
| `ForegroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `Foreground` を供給する参照。解決後は同じ制約を適用 |
| `FontFamily` | `string?`、登録済みファミリー名、指定時は空文字・空白のみ不可 | null：hostの選択 | ホスト登録済みの書体を選択 |
| `FontFamilyToken` | `ThemeToken<string>?` | `null`（参照指定なし） | `FontFamily` を供給する参照。解決後は同じ制約を適用 |
| `FontSize` | `float?`、論理emサイズ、有限、0より大きい | 16 | 文字サイズと計測 |
| `FontSizeToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `FontSize` を供給する参照。解決後は同じ制約を適用 |
| `FontWeight` | `float?`、有限、1〜1000 | 400 | 書体の太さ |
| `FontWeightToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `FontWeight` を供給する参照。解決後は同じ制約を適用 |
| `Italic` | `bool?`、true／false／継承 | false | 斜体の選択 |
| `ItalicToken` | `ThemeToken<bool>?` | `null`（参照指定なし） | `Italic` を供給する参照。解決後は同じ制約を適用 |
| `LineHeight` | `float?`、行高倍率、有限、0より大きい | 1.2 | 行間と文字配置 |
| `LineHeightToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `LineHeight` を供給する参照。解決後は同じ制約を適用 |
| `LetterSpacing` | `float?`、符号付き論理単位、有限、絶対値1024以下 | 0 | 文字間隔 |
| `LetterSpacingToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `LetterSpacing` を供給する参照。解決後は同じ制約を適用 |

表の値は未指定のまま解決した場合のフォールバックです。Styleオブジェクトの初期値は各項目とも `null`（継承）で、明示した0・透明色は継承ではありません。部品Styleはテーマ → 外側Style → 内側Style → 個別指定の順に重ねます。

同じ項目の固定値とToken参照を同じStyleへ指定した場合は固定値が優先されます。内側Styleの参照は外側の固定値を置き換えます。[トークンの定義と解決](../styling/theme.md#型付きテーマトークン)を参照してください。

### 背景・枠・角丸のテーマ

TextBox・TextArea・PasswordBox・NumericBox・DatePicker・TimePicker・Autocompleteは
同じ `TextBoxStyle.ThemeKey` から、次の外観を継承します。

- `Background`／`DisabledBackground`：通常／無効時の背景色。
- `BorderColor`／`FocusBorderColor`：通常／フォーカス時の内側枠。
- `CornerRadius`／`BorderWidth`：有限・非負の角丸と枠幅。
- `ContentPaddingHorizontal`／`ContentPaddingVertical`：外枠から文字領域までの左右／上下の内側余白。
- `CenterSingleLine`：一行入力の行ボックスを文字領域内で上下中央に配置。TextAreaは常に上揃え。
- 各項目の `Token` 接尾辞：同じ型のテーマトークンを参照。

互換用の `LegacyThemes` では透明・枠なしを維持します。テーマ未指定でも標準テーマの面色、1論理単位の枠、
共通の4論理単位の角丸、左右10・上下6の内側余白、一行の上下中央揃えを登録します。
高さが足りない一行入力は上下の余白を縮め、収まる行を余白のために切り取りません。
LegacyThemesの既定は余白0・上揃えです。
背景は保持描画のself記録に含まれ、横／縦スクロールしても枠は移動しません。
文字・選択・キャレットは内側の `TextViewport` でクリップし、
`TextOrigin` を描画・クリック判定・IME矩形に共通使用します。文書と入力セッションの所有権は変更しません。
`Background()[...]` を明示した場合は既存の置換スロットを優先します。
空のスロットを明示すれば、テーマの背景・枠も描画しません。文字領域の余白・揃えは別に適用されます。

Modernテーマの余白は `ModernThemes.InputHorizontalPadding`／`InputVerticalPadding` トークンで一括調整でき、
個別の `TextBoxStyle` では固定値0を指定して余白を解除することもできます。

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

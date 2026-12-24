# UI：数値入力（NumericBox）

数値をキーボードで正確に入力します。

## Playground

`value` で入力欄に表示する数値を変えられます。

値は Controls で変更します。キーボードでの確定はアプリの入力ホストで試してください。

## 基本の使い方

`NumericBox(value: 12.5, min: 0, max: 100)` のように宣言し、文字サービスはホストから受け取ります。小数点や符号の入力は[入力ホスト付きの例](../numeric.md)で検証します。

[実装と検証手順](../numeric.md)。

## バリエーションを試す

[音量を調整する例](../numeric.md#example-volume)で 5 刻みの値を選びます。12.5 のような中間値も受け付けたい場合は、数値入力に切り替えて範囲の上限、下限、入力途中の小数点をそれぞれ検証します。

## 状態とイベント

入力中は `onChanged`、確定時は `onCommitted` を使い分けます。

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

TextBoxと同じ設定を使います。文字色・フォントはTypographyとUiStyle.Text、背景の構造はBackgroundスロットで指定します。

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

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `value` | null | 空欄または有限の数値 |
| `min` | −double.MaxValue | 下限 |
| `max` | double.MaxValue | 上限 |
| `culture` | InvariantCulture | 書式の規則 |

## キーボードとアクセシビリティ

Enter による確定と IME の変換確定を区別します。単位は入力欄の外にも表示します。

## 注意点

入力中のマイナス記号を即座に数値へ置き換えず、確定まで編集を許します。

## 関連項目

[Slider](slider.md) ／ [TextBox](text-box.md) ／ [使い方を組み合わせる](../numeric.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.TextEditing` の NumericBox 定義](../../../../src/UI/Lumyte.UI.TextEditing/Compose.NumericBox.cs)

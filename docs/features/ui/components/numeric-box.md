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
| `SelectionBackground` | `SRgba<float>?`、各成分0〜1 | `PrimaryのRGB・α0.35` | 文字選択範囲の背景色 |
| `CaretColor` | `SRgba<float>?`、各成分0〜1 | `Colors.OnSurface` | キャレットの色 |
| `CompositionUnderlineColor` | `SRgba<float>?`、各成分0〜1 | `Colors.OnSurface` | IME変換中の下線色 |

TextBoxと同じ設定を使います。文字色・フォントはTypographyとUiStyle.Text、背景の構造はBackgroundスロットで指定します。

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

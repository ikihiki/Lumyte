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

- **テーマ経由の設定**：TextBoxと同じ文字設定。
- **継承と適用範囲**：`Typography.Body` と `UiStyle.Text` の `FontFamily`・`FontSize`・`FontWeight`・`Italic`・`LineHeight`・`LetterSpacing` を継承します。
- **個別指定・制限**：`NumericBox.Background()[...]` と `with` は個別指定です。数値の範囲・刻みではなくフォント設定を変更する場合は `Style` を使います。NumericBox専用の配色ThemeKeyはありません。

[テーマとStyleの基本](../styling.md) ／ [部品別対応一覧](../styling/reference.md) ／ [文字設定の全項目](../styling/typography.md)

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

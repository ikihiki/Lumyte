# TimePicker

nullable な `TimeOnly` を `HH:mm` の固定書式で直接編集する TextBox 派生コントロール。上下矢印で一分ずつ選択する。24時間表記を使い、深夜を跨いだ折り返しはしない。時刻一覧 Popup とカレンダー Popup は提供しない。秒・サブ秒を持つ Value、Min、Max は宣言検証で拒否し、暗黙に切り捨てない。

## Playground

Controlsで時刻と範囲を確認できます。固定書式の入力とキー操作は入力ホストで確認してください。

## 使用例

入力用プロバイダーはホストから借用し、このコントロールから破棄しない。以下は状態更新と確定処理も引数で受け取る完全なファクトリ例である。

```csharp
using System;
using Lumyte.UI;
using Lumyte.UI.TextEditing;
using Widget = Lumyte.UI.Widget;
using static Lumyte.UI.TextEditing.Compose;

public static class TimePickerExample
{
    public static Widget Build(
        TimeOnly? value,
        IUiTextLayoutProvider layoutProvider,
        Action<TimeOnly?> setValue,
        Action<TimeOnly?> commitValue)
    {
        return UiEditorTextContext.Provide(layoutProvider, TimePicker(
            width: 200, height: 32,
            value: value,
            min: new TimeOnly(9, 0),
            max: new TimeOnly(18, 0),
            onChanged: setValue,
            onCommitted: commitValue));
    }
}
```

例えば初期値を `new TimeOnly(10, 30)` とし、`setValue` の値を保存して次の宣言の `value` に戻す。`commitValue` は Enter 時の保存処理などに使う。描画と文字位置指定には継承環境の `UiEditorTextContext.Font` が必要である。通常はホストが提供し、この低レベル例では `UiEditorTextContext.Provide` で明示する。書体とサイズは継承した `TextStyle` を使う。

## プロパティ

- `Value` は最後の有効値。null は空欄を表す。
- `Min` と `Max` は包含境界で、既定は `00:00` と `23:59`。逆転した境界と範囲外の非null宣言値は例外になる。
- `IsReadOnly` とサイズは TextBox から継承する。継承した `Text` ではなく `Value` で宣言する。
- 実行要素 `TimePickerElement` の `Value` と `IsValid` で、最後の有効値と現在の編集バッファの妥当性を読める。

## イベント

`OnChanged` は有効な直接編集、空欄化、上下キー選択を通知する。不正入力は値通知をせず、バッファに残す。`OnCommitted` は Enter 時にバッファが有効な場合だけ呼ぶ。継承した `OnTextChanged` は生の文字列を観測するためのもので、型付きの状態保存には `OnChanged` を使う。

## キーボード

上下矢印は修飾キーなしで一分進める／戻す。上下限を超える操作は値を変えない。null からは Min を起点に増減するため、上矢印は Min の一分後、下矢印は通常変更なしとなる。Enter の初回キー押下は有効なバッファを整形して確定する。キーリピートでは再確定しない。Escape は直前の編集開始値ではなく、最後の有効値へ戻す。文字選択とポインター操作は TextBox の入力経路を使う。

## 制約

不正書式、存在しない値、範囲外の入力は `IsValid == false` となり、最後の有効値を保持する。空文字列は有効な null である。宣言更新では編集中の状態を取り消し、宣言値へ戻すため、不正なバッファを維持したい間は無関係な再宣言に注意する。

読み取り専用と IME 変換中は型付きキー操作をしない。ロケール書式、タイムゾーン変換、日付時刻の結合は提供しない。

## 関連

[Autocomplete](autocomplete.md)、[DatePicker](date-picker.md)。

## ソース

- `src/UI/Lumyte.UI.TextEditing/Compose.TimePicker.cs`
- `src/UI/Lumyte.UI.TextEditing/TimePickerElement.cs`
- `tests/UI/Lumyte.UI.TextEditing.Tests/Cpu/DateTimePickerTests.cs`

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

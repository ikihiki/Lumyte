# Autocomplete

文字列を編集し、有限の候補から選ぶコントロール。入力と IME は TextBox、候補の表示とポインター操作は ListBox と借用 Popup ホストを使う。

## Playground

Controlsで入力文字列と候補数を変更できます。候補確定のキー入力は入力ホストで確認してください。

## 使用例

次のメソッドはPopupホストを借用する。入力と候補表示の文字サービスは、標準UIホストの継承環境から取得する。呼び出し側が `popupHost` の寿命を管理する。

```csharp
using System;
using Lumyte.UI;
using Lumyte.UI.Collections;
using static Lumyte.UI.Compose;

public static class CityInput
{
    public static Widget Build(string query, ICollectionPopupHost popupHost,
        Action<string> setQuery, Action<string> selectCity)
    {
        return Autocomplete(width: 240, height: 32, text: query,
            candidates: new[] { "Tokyo", "Kyoto", "Osaka" },
            popupHost: UiArgument<ICollectionPopupHost?>.Constant(popupHost),
            itemTemplate: name => Text(value: name), maxSuggestions: 10,
            onTextChanged: change => setQuery(change.Text), onSelected: selectCity);
    }
}
```

`setQuery` で受けた文字列を保存し、次の宣言の `query` に戻す。`selectCity` は候補確定時の処理である。宣言更新は候補を閉じるため、再構築後は矢印キーまたは次の編集で再び開く。

## プロパティ

- `Text` は編集文字列。候補外の文字列も許可する。
- `Candidates` は必須の有限リスト。採用時にコピーするため、採用後の元配列の変更は反映しない。更新は新しい宣言で渡す。採用中の並行変更はしない。null リストと null 要素は拒否する。
- `PopupHost` と `ItemTemplate` は必須。テンプレートは呼び出しごとに新しい Widget を返す。
- `MaxSuggestions` は正数で既定20件。`PopupSize` は正の有限サイズで既定240×160。
- `IsReadOnly`、サイズ指定は TextBox から継承する。文字サービスと `TextStyle` は継承環境から取得する。

## イベント

`OnTextChanged` は通常の確定文字列変更を通知する。候補確定では文字列を置き換え、`OnTextChanged` を一度だけ通知してから `OnSelected` を呼ぶ。通知中にアンマウント、宣言置換、別の編集や Popup 再開が発生した場合は古い確定の `OnSelected` を呼ばない。IME の未確定文字列は `OnCompositionChanged` で扱う。

候補に改行が含まれる場合、編集本文と `OnTextChanged` は単一行へ正規化する。`OnSelected` は選択した元の候補文字列を返す。標準 `CollectionPopupHost` は `Suggestion` モードで編集欄のキーボードフォーカスを維持し、ポインターによる候補選択も受け付ける。

## キーボードとポインター

修飾キーなしの上下矢印で候補を開く。初期候補は先頭で、開いた後の上下矢印は末尾と先頭を循環する。Enter の初回キー押下は現在候補を確定し、Escape は候補だけを閉じる。候補行のポインター操作も同じ確定処理を通る。

## 制約

大文字小文字を区別しない Ordinal 部分一致で検索し、元の順序を保つ。重複除去は Ordinal のため `Tokyo` と `tokyo` は別候補である。空入力は全候補を件数制限して表示し、一致なしでは開かない。全件を同期走査するため、大規模データや非同期検索には向かない。

IME 変換中は候補を開かない。読み取り専用では編集と候補確定を行わない。Escape、宣言更新、アンマウントで借用 Popup の要求を解放し、古い要求からの確定を無視する。ホスト自身は破棄しない。独自ホストは `UiEditorTextContext.Provide` と `UiTextContext.Provide` で入力・表示サービスを供給する。Popupホストはグローバルに取得しない。

## 関連

[DatePicker](date-picker.md)、[TimePicker](time-picker.md)。

## ソース

- `src/UI/Lumyte.UI.Collections/Compose.Autocomplete.cs`
- `src/UI/Lumyte.UI.Collections/AutocompleteElement.cs`
- `tests/UI/Lumyte.UI.Collections.Tests/AutocompleteTests.cs`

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

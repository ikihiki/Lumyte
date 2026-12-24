# PasswordBox

`PasswordBox` はアプリが値を所有するテキスト編集部品である。宣言は受動的な Widget、実行時の状態は `PasswordBoxElement` が保持する。

## Playground

Controlsに入力した見本の文字列をマスクして表示します。実際の秘密値を見本へ入力しないでください。

## 利用例

```csharp
using Lumyte.Graphics.Text.Parley;
using Lumyte.UI.TextEditing;
using Lumyte.UI.TextEditing.Parley;

// engine はホストが生成・所有するフォント登録済みのエンジン。
static Compose.Definitions.PasswordBox CreateEditor(
    ParleyTextEngine2D engine, string value, Action<string> update)
{
    var provider = new ParleyUiTextLayoutProvider(engine);
    return UiEditorTextContext.Provide(provider, new Compose.Definitions.PasswordBox
    {
        Text = value,
        OnTextChanged = change => update(change.Text),
    });
}
```

通常のアプリではホストがフォントを継承環境へ提供する。上の低レベル例は `UiEditorTextContext.Provide` で明示的に提供する。書体とサイズは継承した `TextStyle` を使う。

ホストは既存の `UiTextInputConnection` を接続する。入力のたびに `OnTextChanged` が通知され、アプリは次の宣言へ値を戻す。キーを保った再構築では文書、選択、IME 組み立てを引き継ぐ。`IsReadOnly` は利用者による変更を禁止するが、アプリからの値更新は許可する。

## 動作と制約

`PasswordBoxElement.IsPassword` は常に `true` である。描画提供者には UTF-16 コード単位ごとの黒丸だけを渡す。コピーと切り取りは何もせず、貼り付けは通常どおり編集する。診断ホストの `ReadValue` は検査を許可したホストでも例外になる。

これは暗号化された保管庫ではない。`Text`、`Document`、明示的な変更通知と OS の入力セッションには平文の managed string が存在する。メモリ消去、ダンプからの保護、文字数の秘匿は保証しない。アプリはこれらをログへ書かず、不要な参照を保持しない。IME の候補表示は OS の責務であり、周囲からの覗き見防止は保証しない。

レイアウト提供者は借用であり、呼び出し側が寿命を管理する。レイアウト作成またはリビジョン検査が失敗した場合は以前のレイアウトを公開したまま例外を返す。提供者がない場合は描画しない。

ブラウザーのDOMプロキシにも `ITextDocumentNavigator.AllowsClipboardExport` を伝え、コピー・切り取り・ドラッグ開始と切り取り由来の削除を抑止する。通常の入力欄へ移ると許可状態を戻す。これはOSやブラウザー拡張からの本文取得を防ぐ保管機構ではない。

## 主なプロパティと操作

- `Text` は制御値、`OnTextChanged` は確定値の変更通知。`OnCompositionChanged` は IME の組み立て通知。
- `UiEditorTextContext.Font` は描画・ヒットテストを担う継承サービス。`IsReadOnly` の既定値は `false`。
- 左右矢印、Home/End、Shift による選択、Backspace/Delete、Ctrl+A、貼り付けは既存の入力接続を利用する。
- 文書の既定上限は UTF-16 の 32768 コード単位。単独サロゲートは拒否する。公開プロパティに最大長変更機能はない。
- Enter による改行挿入とコピー・切り取りは無効。改行を含む値は単一行へ正規化する。表示切り替え（reveal）機能は提供しない。

## 関連

[秘密値編集の ADR](../../../adr/ui/UI-0044-password-editor.md)、
[TextArea](text-area.md)。
実装は `src/UI/Lumyte.UI.TextEditing/PasswordBoxElement.cs`、
入力制限は `src/UI/Lumyte.UI.Windowing.TextInput/UiTextInputConnection.cs`、
検証は `tests/UI/Lumyte.UI.TextEditing.Tests/Integration/PriorityEditorConnectionTests.cs`。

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

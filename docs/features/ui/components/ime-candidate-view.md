# UI：IME候補（ImeCandidateView）

文字の変換候補を一覧で表示します。

## Playground

`width` で候補一覧の幅を変えられます。

見本の候補は `first`、`second`、`third` で変更できます。OS の IME は起動しません。

## 基本の使い方

`ImeCandidateView(candidates: snapshot)` に入力セッションから届いた情報を渡します。

[実装と検証手順](../text-editing.md)。

## バリエーションを試す

[文字入力の実装](../text-editing.md)でアプリ内に候補を出す場合と、OS に表示を任せる場合を比べます。前者では候補を選ぶ間だけ一覧を出し、確定・キャンセル時に閉じます。実際の変換には IME を使える環境が必要です。

## 状態とイベント

次の候補スナップショットが届いたら置き換え、変換終了後は表示を外します。

## テーマ・スタイルのリファレンス

`ImeCandidateStyle.ThemeKey` をThemeまたはUiStyleへ登録できます。個別指定は `style: new ImeCandidateStyle { ... }` です。nullのプロパティは継承し、部品の `style:` が最後に重なります。

| プロパティ | 型・制約 | 未指定時の標準解決値 | 役割・適用先 |
| --- | --- | --- | --- |
| `Background` | `SRgba<float>?`、各成分0〜1 | `Colors.Surface` | 標準背景の色 |
| `BackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `Background` を供給する参照。解決後は同じ制約を適用 |
| `Foreground` | `SRgba<float>?`、各成分0〜1 | `Colors.OnSurface` | 非選択候補の文字色 |
| `ForegroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `Foreground` を供給する参照。解決後は同じ制約を適用 |
| `SelectedBackground` | `SRgba<float>?`、各成分0〜1 | `Colors.Primary` | 選択時の背景色 |
| `SelectedBackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `SelectedBackground` を供給する参照。解決後は同じ制約を適用 |
| `SelectedForeground` | `SRgba<float>?`、各成分0〜1 | `Colors.OnPrimary` | 選択候補の文字色 |
| `SelectedForegroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `SelectedForeground` を供給する参照。解決後は同じ制約を適用 |
| `Padding` | `float?`、有限・0以上 | `6` | 候補の内側余白（論理単位） |
| `PaddingToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `Padding` を供給する参照。解決後は同じ制約を適用 |
| `RowSpacing` | `float?`、有限・0以上 | `2` | 候補行の間隔（論理単位） |
| `RowSpacingToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `RowSpacing` を供給する参照。解決後は同じ制約を適用 |

候補と選択候補の描画色・行の余白に適用します。文字の形・大きさはTypographyとUiStyle.Textを継承します。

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
| `candidates` | null | 候補のスナップショット |

## キーボードとアクセシビリティ

候補を操作するキーをアプリのショートカットと競合させないようにします。

## 注意点

OS 側の候補ウィンドウとの二重表示に注意します。実際の変換は Windows 上で確認します。

## 関連項目

[TextBox](text-box.md) ／ [Popup](popup.md) ／ [使い方を組み合わせる](../text-editing.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.TextEditing` の ImeCandidateView 定義](../../../../src/UI/Lumyte.UI.TextEditing/Compose.ImeCandidateView.cs)

# UI：ラジオボタンの選択肢（RadioButton）

択一式のグループで候補を一つ表します。

## Playground

`markSize` で選択マークの大きさを変えられます。

## 基本の使い方

`RadioButton(key: "high", automationName: "高画質")[label]` のように親の選択キーと一致させます。

[RadioGroup と一緒に試す](../controls.md#example-try-radio-group)。

## バリエーションを試す

[画質の例](../controls.md#example-try-radio-group)で「標準」から「高画質」へ切り替えます。選択の印が移動し、下の通信量も「多め」に変わります。

## 状態とイベント

選択状態を別々に持たせず、グループの `selectedKey` と `onChanged` で管理します。

## テーマ・スタイルのリファレンス

`RadioButtonStyle.ThemeKey` をThemeまたはUiStyleへ登録できます。個別指定は `style: new RadioButtonStyle { ... }` です。nullのプロパティは継承し、部品の `style:` が最後に重なります。

| プロパティ | 型・制約 | 未指定時の標準解決値 | 役割・適用先 |
| --- | --- | --- | --- |
| `Foreground` | `SRgba<float>?`、各成分0〜1 | `Colors.OnPrimary` | マーク・記号の描画色（子Textの文字色ではありません） |
| `ForegroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `Foreground` を供給する参照。解決後は同じ制約を適用 |
| `TrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.DisabledSurface` | 通常時のトラック色 |
| `TrackColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `TrackColor` を供給する参照。解決後は同じ制約を適用 |
| `SelectedTrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.Primary` | 選択／オン時のトラック色 |
| `SelectedTrackColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `SelectedTrackColor` を供給する参照。解決後は同じ制約を適用 |
| `HoverTrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.Outline` | ホバー時のトラック色 |
| `HoverTrackColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `HoverTrackColor` を供給する参照。解決後は同じ制約を適用 |
| `PressedTrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.Primary` | 押下時のトラック色 |
| `PressedTrackColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `PressedTrackColor` を供給する参照。解決後は同じ制約を適用 |
| `DisabledTrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.DisabledSurface` | 無効時のトラック色 |
| `DisabledTrackColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `DisabledTrackColor` を供給する参照。解決後は同じ制約を適用 |
| `DisabledForeground` | `SRgba<float>?`、各成分0〜1 | `Colors.OnDisabledSurface` | 無効時のマーク・記号の描画色 |
| `DisabledForegroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `DisabledForeground` を供給する参照。解決後は同じ制約を適用 |
| `MarkSize` | `float?`、有限・0以上 | `18` | マーク領域の寸法（論理単位） |
| `MarkSizeToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `MarkSize` を供給する参照。解決後は同じ制約を適用 |
| `Gap` | `float?`、有限・0以上 | `6` | マークと内容の間隔（論理単位） |
| `GapToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `Gap` を供給する参照。解決後は同じ制約を適用 |
| `CornerRadius` | `float?`、有限・0以上 | `9` | 標準描画の角丸半径（論理単位） |
| `CornerRadiusToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `CornerRadius` を供給する参照。解決後は同じ制約を適用 |

RadioGroupの選択状態でSelectedTrackColorを選びます。子Textの文字設定とは独立です。

[テーマの定義と優先順位](../styling/theme.md) ／ [部品別対応一覧](../styling/reference.md)

表の値は未指定のまま解決した場合のフォールバックです。Styleオブジェクトの初期値は各項目とも `null`（継承）で、明示した0・透明色は継承ではありません。部品Styleはテーマ → 外側Style → 内側Style → 個別指定の順に重ねます。

同じ項目の固定値とToken参照を同じStyleへ指定した場合は固定値が優先されます。内側Styleの参照は外側の固定値を置き換えます。[トークンの定義と解決](../styling/theme.md#型付きテーマトークン)を参照してください。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `markSize` | 18 | マークの大きさ |
| `gap` | 6 | ラベルとの間隔 |

## キーボードとアクセシビリティ

候補は短く区別できる名前にし、フォーカスと選択済みの状態を区別します。

## 注意点

単独のオン・オフには Switch を使います。

## 関連項目

[RadioGroup](radio-group.md) ／ [Switch](switch.md) ／ [使い方を組み合わせる](../controls.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の RadioButton 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.RadioButton.cs)

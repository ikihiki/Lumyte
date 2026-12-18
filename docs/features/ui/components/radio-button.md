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

`RadioButtonStyle.ThemeKey` をThemeまたはUiStyleへ登録できます。nullのプロパティは継承し、部品の `style:` が最後に重なります。

| プロパティ | 型・制約 | 既定値 |
| --- | --- | --- |
| `Foreground` | `SRgba<float>?`、各成分0〜1 | `Colors.OnPrimary` |
| `TrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.DisabledSurface` |
| `SelectedTrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.Primary` |
| `HoverTrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.Outline` |
| `PressedTrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.Primary` |
| `DisabledTrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.DisabledSurface` |
| `DisabledForeground` | `SRgba<float>?`、各成分0〜1 | `Colors.OnDisabledSurface` |
| `MarkSize` | `float?`、有限・0以上 | `18` |
| `Gap` | `float?`、有限・0以上 | `6` |
| `CornerRadius` | `float?`、有限・0以上 | `9` |

RadioGroupの選択状態でSelectedTrackColorを選びます。子Textの文字設定とは独立です。

状態色は無効→pressed→hover→通常の順で選びます。該当する状態プロパティのない部品には、その状態色はありません。

[テーマの定義と優先順位](../styling/theme.md) ／ [部品別対応一覧](../styling/reference.md)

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

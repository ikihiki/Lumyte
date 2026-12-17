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

- **テーマ経由の設定**：専用ThemeKeyなし。
- **継承と適用範囲**：マーク・トラックはテーマ色を自動参照しません。
- **個別指定・制限**：`foreground`・`trackColor`・`markSize`・`gap` は直接引数です。Backgroundスロットで装飾し、子Textの文字設定はその子が継承します。ButtonStyleの登録では本体の色は変わりません。

[テーマとStyleの基本](../styling.md) ／ [部品別対応一覧](../styling/reference.md) ／ [文字設定の全項目](../styling/typography.md)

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

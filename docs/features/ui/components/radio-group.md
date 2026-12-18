# UI：ラジオボタン（RadioGroup）

複数の候補から一つだけを選びます。

## 選択中の項目

`selectedKey` で選択する項目を指定します。

<!-- lumyte:example id=look-radio-group kind=drawing2d -->
```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.WithLabels((light, dark) =>
    RadioGroup(selectedKey: "standard", with: [Align.Center()])[
        RadioButton(key: "standard", height: 36, automationName: "標準")[
            Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: "標準"))],
        RadioButton(key: "high", height: 36, automationName: "高画質")[
            Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: "高画質"))]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## Playground

`selectedKey` で選ぶ画質を切り替えられます。

## テーマ・スタイルのリファレンス

この部品自身に登録できる専用Styleプロパティはありません。

| 項目 | 対応・適用先 |
| --- | --- |
| テーマ経由の設定 | 枠組み本体の専用ThemeKeyなし。 |
| 継承と適用範囲 | 同一Surface上の子が参照するTheme／Styleは継承されますが、本体の装飾を一括変更する登録はありません。 |
| 個別指定・制限 | 各RadioButtonとBackgroundの宣言で外観を指定します。そこに配置した標準ButtonはButtonStyle、Textは文字設定をそれぞれ参照します。 |

[テーマとStyleの解決順序](../styling/theme.md) ／ [文字設定の詳細](../styling/typography.md)

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `selectedKey` | null | 選択している子のキー |
| `onChanged` | null | 選択先のキーを通知 |

## キーボードとアクセシビリティ

各候補に名前を付け、キーボードで選択しても同じ状態に変わるか確かめます。

## 注意点

キーの重複を避けます。複数選べる場合は CheckBox を使います。

## 関連部品

[画質の選択を表示に反映する](../controls.md#example-try-radio-group) ／ [RadioButton](radio-button.md) ／ [CheckBox](check-box.md) ／ [ListBox](list-box.md) ／ [使い方を組み合わせる](../controls.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の RadioGroup 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.RadioGroup.cs)

<!-- docs:guide-examples -->

## 画質の選択を表示に反映する

「標準」「高画質」のいずれかを選ぶと、下の表示が変わります。

<!-- lumyte:example id=try-radio-group kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;

var quality = Signal.Create<string?>("standard");

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        RadioGroup(selectedKey: quality.Value, onChanged: key => quality.Value = key)[
            RadioButton(key: "standard", height: 36, automationName: "標準")[
                Text(value: "標準")],
            RadioButton(key: "high", height: 36, automationName: "高画質")[
                Text(value: "高画質")]],
        Text(value: quality.Value == "high" ? "通信量：多め" : "通信量：通常")
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

[候補を縦の一覧にする](../components/list-box.md) — 選択肢が増えたらリストの行に置き換え、キーの扱いを比べます。

個々の子ではなく、親が `selectedKey` を一つだけ保持します。表示名は変えてもキーは維持します。

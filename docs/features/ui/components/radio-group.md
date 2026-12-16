# UI：ラジオボタン（RadioGroup）

候補のうち一つだけを有効にします。中に RadioButton を並べます。

## 基本の使い方

「標準」「高画質」のいずれかを選ぶと、下の表示が変わります。

<!-- lumyte:example id=try-radio-group kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var quality = Signal.Create<string?>("standard");

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        RadioGroup(selectedKey: quality.Value, onChanged: key => quality.Value = key)[
            RadioButton(key: "standard", height: 36, automationName: "標準")[
                Text(value: "標準", layoutProvider: font)],
            RadioButton(key: "high", height: 36, automationName: "高画質")[
                Text(value: "高画質", layoutProvider: font)]],
        Text(value: quality.Value == "high" ? "通信量：多め" : "通信量：通常", layoutProvider: font)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

## バリエーションを試す

[候補を縦の一覧にする](../components/list-box.md) — 選択肢が増えたらリストの行に置き換え、キーの扱いを比べます。

## 状態とイベント

個々の子ではなく、親が `selectedKey` を一つだけ保持します。表示名は変えてもキーは維持します。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `selectedKey` | null | 選択している子のキー |
| `onChanged` | null | 選択先のキーを通知 |

## キーボードとアクセシビリティ

各候補に名前を付け、キーボードで選択しても同じ状態に変わるか確かめます。

## 注意点

キーの重複を避けます。複数選べる場合は CheckBox を使います。

## 関連項目

[RadioButton](radio-button.md) ／ [CheckBox](check-box.md) ／ [ListBox](list-box.md) ／ [使い方を組み合わせる](../controls.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の RadioGroup 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.RadioGroup.cs)

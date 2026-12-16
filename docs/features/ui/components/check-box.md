# UI：チェックボックス（CheckBox）

独立した項目の確認や複数選択に使います。複数項目では一項目ごとに状態を用意します。

## 確認の有無を表示する

チェックを入れたり外したりして、下の案内を確認します。

<!-- lumyte:example id=consent kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var agreed = Signal.Create<bool?>(false);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        CheckBox(isChecked: agreed.Value, onChanged: v => agreed.Value = v,
            height: 36, automationName: "手順を確認しました")[
            Text(value: "手順を確認しました", layoutProvider: font)],
        Text(value: agreed.Value == true ? "次へ進めます" : "確認待ち", layoutProvider: font)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
example.MovePointer(new(26, 32));
example.Click();
if (example.Snapshot.Revision == 0 || example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected the control to handle the click and render.");
}
```

## 未決定を区別する

「全選択」を押すたび、未選択 → 選択 → 一部のみの順に変わります。

<!-- lumyte:example id=mixed kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var all = Signal.Create<bool?>(false);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        CheckBox(threeState: true, isChecked: all.Value, height: 36,
            onChanged: v => all.Value = v, automationName: "全選択")[
            Text(value: "全選択", layoutProvider: font)],
        Text(value: all.Value switch { true => "選択", false => "未選択", null => "一部のみ" },
            layoutProvider: font)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
example.MovePointer(new(27, 33));
example.Click();
if (example.Snapshot.Revision == 0 || example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected the control to handle the click and render.");
}
```

## バリエーションを試す

[一つだけ選ぶ](../components/radio-group.md) — 複数項目を独立にチェックしたい場合と違い、一つを選ぶと他は解除されます。

## 状態とイベント

`onChanged` は `bool?` を渡します。三状態では `null` を「一部のみ」などの意味に割り当てられます。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `isChecked` | false | チェック状態 |
| `threeState` | false | null を含めて切り替える |
| `onChanged` | null | 新しい状態を受け取る |

## キーボードとアクセシビリティ

Space で切り替えます。どの項目への同意かをラベルに書きます。

## 注意点

未決定と未選択を区別する場合は、`null` を `false` に変換せず保持します。

## 関連項目

[RadioGroup](radio-group.md) ／ [Switch](switch.md) ／ [使い方を組み合わせる](../controls.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の CheckBox 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.CheckBox.cs)

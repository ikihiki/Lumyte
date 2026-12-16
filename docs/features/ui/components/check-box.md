# UI：チェックボックス（CheckBox）

複数の項目を個別に選ぶために使います。

<!-- lumyte:example id=look-basic kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;

return UiPreview.Show(() =>
    CheckBox(isChecked: true, markSize: 22, gap: 0,
        trackColor: new SRgba<float>(0.03f, 0.49f, 0.45f, 1),
        foreground: new SRgba<float>(0.89f, 0.96f, 0.94f, 1),
        automationName: "確認", with: [Align.Center()]));
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## 選択状態

`isChecked` で未選択・選択・一部を示します。

<!-- lumyte:example id=look-state kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;

return UiPreview.Show(() =>
    Stack(width: 114, height: 22, orientation: UiOrientation.Horizontal, spacing: 24,
        with: [Align.Center()])[
        CheckBox(isChecked: false, markSize: 22, gap: 0,
            trackColor: new SRgba<float>(0.03f, 0.49f, 0.45f, 1),
            foreground: new SRgba<float>(0.89f, 0.96f, 0.94f, 1),
            automationName: "確認", with: [Align.Center()]),
        CheckBox(isChecked: true, markSize: 22, gap: 0,
            trackColor: new SRgba<float>(0.03f, 0.49f, 0.45f, 1),
            foreground: new SRgba<float>(0.89f, 0.96f, 0.94f, 1),
            automationName: "確認", with: [Align.Center()]),
        CheckBox(threeState: true, isChecked: (bool?)null, markSize: 22, gap: 0,
            trackColor: new SRgba<float>(0.03f, 0.49f, 0.45f, 1),
            foreground: new SRgba<float>(0.89f, 0.96f, 0.94f, 1),
            automationName: "確認", with: [Align.Center()])
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## サイズ

`markSize` でマークの大きさを変えます。

<!-- lumyte:example id=look-size kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;

return UiPreview.Show(() =>
    Stack(width: 160, height: 28, orientation: UiOrientation.Horizontal, spacing: 24,
        with: [Align.Center()])[
        CheckBox(isChecked: true, markSize: 16, gap: 0,
            trackColor: new SRgba<float>(0.03f, 0.49f, 0.45f, 1),
            foreground: new SRgba<float>(0.89f, 0.96f, 0.94f, 1),
            automationName: "確認", with: [Align.Center()]),
        CheckBox(isChecked: true, markSize: 20, gap: 0,
            trackColor: new SRgba<float>(0.03f, 0.49f, 0.45f, 1),
            foreground: new SRgba<float>(0.89f, 0.96f, 0.94f, 1),
            automationName: "確認", with: [Align.Center()]),
        CheckBox(isChecked: true, markSize: 24, gap: 0,
            trackColor: new SRgba<float>(0.03f, 0.49f, 0.45f, 1),
            foreground: new SRgba<float>(0.89f, 0.96f, 0.94f, 1),
            automationName: "確認", with: [Align.Center()]),
        CheckBox(isChecked: true, markSize: 28, gap: 0,
            trackColor: new SRgba<float>(0.03f, 0.49f, 0.45f, 1),
            foreground: new SRgba<float>(0.89f, 0.96f, 0.94f, 1),
            automationName: "確認", with: [Align.Center()])
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## カラー

`trackColor` で背景の色を変えます。

<!-- lumyte:example id=look-color kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;

return UiPreview.Show(() =>
    Stack(width: 160, height: 22, orientation: UiOrientation.Horizontal, spacing: 24,
        with: [Align.Center()])[
        CheckBox(isChecked: true, markSize: 22, gap: 0,
            trackColor: new SRgba<float>(0.03f, 0.49f, 0.45f, 1),
            foreground: new SRgba<float>(0.89f, 0.96f, 0.94f, 1),
            automationName: "確認", with: [Align.Center()]),
        CheckBox(isChecked: true, markSize: 22, gap: 0,
            trackColor: new SRgba<float>(0.17f, 0.39f, 0.79f, 1),
            foreground: new SRgba<float>(0.89f, 0.96f, 0.94f, 1),
            automationName: "確認", with: [Align.Center()]),
        CheckBox(isChecked: true, markSize: 22, gap: 0,
            trackColor: new SRgba<float>(0.45f, 0.31f, 0.75f, 1),
            foreground: new SRgba<float>(0.89f, 0.96f, 0.94f, 1),
            automationName: "確認", with: [Align.Center()]),
        CheckBox(isChecked: true, markSize: 22, gap: 0,
            trackColor: new SRgba<float>(0.74f, 0.23f, 0.33f, 1),
            foreground: new SRgba<float>(0.89f, 0.96f, 0.94f, 1),
            automationName: "確認", with: [Align.Center()])
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## 無効

`isEnabled: false` で操作を無効にします。

<!-- lumyte:example id=look-disabled kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;

return UiPreview.Show(() =>
    Stack(width: 68, height: 22, orientation: UiOrientation.Horizontal, spacing: 24,
        with: [Align.Center()])[
        CheckBox(isEnabled: false, isChecked: false, markSize: 22, gap: 0,
            trackColor: new SRgba<float>(0.64f, 0.70f, 0.73f, 1),
            foreground: new SRgba<float>(0.89f, 0.96f, 0.94f, 1),
            automationName: "確認", with: [Align.Center()]),
        CheckBox(isEnabled: false, isChecked: true, markSize: 22, gap: 0,
            trackColor: new SRgba<float>(0.64f, 0.70f, 0.73f, 1),
            foreground: new SRgba<float>(0.89f, 0.96f, 0.94f, 1),
            automationName: "確認", with: [Align.Center()])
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

`isChecked` で選択状態を試せます。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `markSize` | 18 | マークの寸法 |
| `trackColor` | 青系 | 背景色 |
| `isEnabled` | true | 入力を受け付けるか |
| `isChecked` | false | チェック状態 |
| `threeState` | false | null を含めて切り替える |
| `onChanged` | null | 新しい状態を受け取る |

## キーボードとアクセシビリティ

Space で切り替えます。どの項目への同意かをラベルに書きます。

## 注意点

無効の見本では `trackColor` も灰色に指定しています。
未決定と未選択を区別する場合は、`null` を `false` に変換せず保持します。

## 関連部品

[状態とイベント](../concepts/state.md) ／ [操作例](../controls.md#example-consent) ／ [RadioGroup](radio-group.md) ／ [Switch](switch.md) ／ [使い方を組み合わせる](../controls.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の CheckBox 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.CheckBox.cs)

<!-- docs:guide-examples -->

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

[一つだけ選ぶ](../components/radio-group.md) — 複数項目を独立にチェックしたい場合と違い、一つを選ぶと他は解除されます。

`onChanged` は `bool?` を渡します。三状態では `null` を「一部のみ」などの意味に割り当てられます。

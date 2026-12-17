# UI：スイッチ（Switch）

通知などの設定をオン・オフします。

<!-- lumyte:example id=look-basic kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    Switch(isOn: true, markSize: 40, gap: 0,
        trackColor: new SRgba<float>(0.03f, 0.49f, 0.45f, 1),
        foreground: new SRgba<float>(0.14f, 0.23f, 0.29f, 1),
        automationName: "通知", with: [Align.Center()]));
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## オフとオン

`isOn` でオンとオフを切り替えます。

<!-- lumyte:example id=look-state kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    Stack(width: 104, height: 40, orientation: UiOrientation.Horizontal, spacing: 24,
        with: [Align.Center()])[
        Switch(isOn: false, markSize: 40, gap: 0,
            trackColor: new SRgba<float>(0.03f, 0.49f, 0.45f, 1),
            foreground: new SRgba<float>(0.14f, 0.23f, 0.29f, 1),
            automationName: "通知", with: [Align.Center()]),
        Switch(isOn: true, markSize: 40, gap: 0,
            trackColor: new SRgba<float>(0.03f, 0.49f, 0.45f, 1),
            foreground: new SRgba<float>(0.14f, 0.23f, 0.29f, 1),
            automationName: "通知", with: [Align.Center()])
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

`markSize` でスイッチの大きさを変えます。

<!-- lumyte:example id=look-size kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    Stack(width: 216, height: 48, orientation: UiOrientation.Horizontal, spacing: 24,
        with: [Align.Center()])[
        Switch(isOn: true, markSize: 24, gap: 0,
            trackColor: new SRgba<float>(0.03f, 0.49f, 0.45f, 1),
            foreground: new SRgba<float>(0.14f, 0.23f, 0.29f, 1),
            automationName: "通知", with: [Align.Center()]),
        Switch(isOn: true, markSize: 32, gap: 0,
            trackColor: new SRgba<float>(0.03f, 0.49f, 0.45f, 1),
            foreground: new SRgba<float>(0.14f, 0.23f, 0.29f, 1),
            automationName: "通知", with: [Align.Center()]),
        Switch(isOn: true, markSize: 40, gap: 0,
            trackColor: new SRgba<float>(0.03f, 0.49f, 0.45f, 1),
            foreground: new SRgba<float>(0.14f, 0.23f, 0.29f, 1),
            automationName: "通知", with: [Align.Center()]),
        Switch(isOn: true, markSize: 48, gap: 0,
            trackColor: new SRgba<float>(0.03f, 0.49f, 0.45f, 1),
            foreground: new SRgba<float>(0.14f, 0.23f, 0.29f, 1),
            automationName: "通知", with: [Align.Center()])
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

`trackColor` でトラックの色を変えます。

<!-- lumyte:example id=look-color kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    Stack(width: 232, height: 40, orientation: UiOrientation.Horizontal, spacing: 24,
        with: [Align.Center()])[
        Switch(isOn: true, markSize: 40, gap: 0,
            trackColor: new SRgba<float>(0.03f, 0.49f, 0.45f, 1),
            foreground: new SRgba<float>(0.14f, 0.23f, 0.29f, 1),
            automationName: "通知", with: [Align.Center()]),
        Switch(isOn: true, markSize: 40, gap: 0,
            trackColor: new SRgba<float>(0.17f, 0.39f, 0.79f, 1),
            foreground: new SRgba<float>(0.14f, 0.23f, 0.29f, 1),
            automationName: "通知", with: [Align.Center()]),
        Switch(isOn: true, markSize: 40, gap: 0,
            trackColor: new SRgba<float>(0.45f, 0.31f, 0.75f, 1),
            foreground: new SRgba<float>(0.14f, 0.23f, 0.29f, 1),
            automationName: "通知", with: [Align.Center()]),
        Switch(isOn: true, markSize: 40, gap: 0,
            trackColor: new SRgba<float>(0.74f, 0.23f, 0.33f, 1),
            foreground: new SRgba<float>(0.14f, 0.23f, 0.29f, 1),
            automationName: "通知", with: [Align.Center()])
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

return UiPreview.Show(() =>
    Stack(width: 104, height: 40, orientation: UiOrientation.Horizontal, spacing: 24,
        with: [Align.Center()])[
        Switch(isEnabled: false, isOn: false, markSize: 40, gap: 0,
            trackColor: new SRgba<float>(0.64f, 0.70f, 0.73f, 1),
            foreground: new SRgba<float>(0.14f, 0.23f, 0.29f, 1),
            automationName: "通知", with: [Align.Center()]),
        Switch(isEnabled: false, isOn: true, markSize: 40, gap: 0,
            trackColor: new SRgba<float>(0.64f, 0.70f, 0.73f, 1),
            foreground: new SRgba<float>(0.14f, 0.23f, 0.29f, 1),
            automationName: "通知", with: [Align.Center()])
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

`isOn` と `markSize` で状態と大きさを試せます。

## テーマ・スタイルのリファレンス

- **テーマ経由の設定**：専用ThemeKeyなし。
- **継承と適用範囲**：マーク・トラックはテーマ色を自動参照しません。
- **個別指定・制限**：`foreground`・`trackColor`・`markSize`・`gap` は直接引数です。Backgroundスロットで装飾し、子Textの文字設定はその子が継承します。ButtonStyleの登録では本体の色は変わりません。

[テーマとStyleの基本](../styling.md) ／ [部品別対応一覧](../styling/reference.md) ／ [文字設定の全項目](../styling/typography.md)

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `trackColor` | 青系 | トラックの色 |
| `isEnabled` | true | 入力を受け付けるか |
| `isOn` | false | 有効かどうか |
| `onChanged` | null | 変更後の bool を受け取る |
| `markSize` | 18 | マークの基準寸法 |
| `gap` | 6 | ラベルまでの間隔 |

## キーボードとアクセシビリティ

フォーカスして Space で切り替えます。ラベルは「通知を有効にする」のように固定し、状態を別に読み取れるようにします。

## 注意点

無効の見本では `trackColor` も灰色に指定しています。
未決定を含む三状態は表せません。三状態には CheckBox を使います。

## 関連部品

[状態とイベント](../concepts/state.md) ／ [操作例](../controls.md#example-notifications) ／ [CheckBox](check-box.md) ／ [ToggleButton](toggle-button.md) ／ [Slider](slider.md) ／ [使い方を組み合わせる](../controls.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の Switch 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.Switch.cs)

<!-- docs:guide-examples -->

## 通知を切り替える

`onChanged` で通知設定を更新します。

<!-- lumyte:example id=notifications kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;

var notify = Signal.Create(false);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Switch(isOn: notify.Value, onChanged: value => notify.Value = value,
            height: 36, automationName: "通知を有効にする")[
            Text(value: "通知を有効にする")],
        Text(value: notify.Value ? "通知：オン" : "通知：オフ")
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
example.MovePointer(new(33, 34));
example.Click();
if (example.Snapshot.Revision == 0 || example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected the control to handle the click and render.");
}
```

## 利用できない設定を示す

`isEnabled` で入力を止め、ラベルで理由を示します。

<!-- lumyte:example id=locked kind=drawing2d -->
```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Switch(isEnabled: false, automationName: "自動同期")[
            Text(value: "自動同期")],
        Text(value: "ログインが必要です")
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

[通知と音量を同じ画面に置く](../tutorial/inputs.md) — 別の項目を変更しても通知の状態を保つ例です。

`isOn` で状態を渡し、`onChanged` で通知された新しい値を保存します。手動で再反転しません。

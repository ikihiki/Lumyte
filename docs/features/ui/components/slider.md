# UI：スライダー（Slider）

音量のような値を範囲から選びます。正確な数値を入力するなら NumericBox、両端を選ぶなら RangeSlider です。

## 音量を調整する

トラックの位置をクリックします。5ポイント単位で上の数値が変わります。

<!-- lumyte:example id=volume kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var volume = Signal.Create(65d);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Text(value: $"音量 {volume.Value}%", layoutProvider: font),
        Slider(min: 0, max: 100, step: 5, value: volume.Value,
            onChanged: v => volume.Value = v, automationName: "音量",
            width: 240, height: 32)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
example.MovePointer(new(208, 62));
example.Click();
if (example.Snapshot.Revision == 0 || example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected the control to handle the click and render.");
}
```

## 縦向きにする

上に行くほど大きくするため、縦向きの既定方向を反転しています。

<!-- lumyte:example id=vertical kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var level = Signal.Create(4d);

return UiPreview.WithText(font =>
    Stack(orientation: UiOrientation.Horizontal, spacing: 16, with: [Padding.All(16)])[
        Slider(orientation: UiOrientation.Vertical, isReversed: true, max: 10,
            step: 1, value: level.Value, onChanged: v => level.Value = v,
            automationName: "明るさ", width: 36, height: 140),
        Text(value: $"明るさ {level.Value}", layoutProvider: font)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
example.MovePointer(new(32, 32));
example.Click();
if (example.Snapshot.Revision == 0 || example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected the control to handle the click and render.");
}
```

## 刻み幅を指定する

1から5までの整数だけを選べます。

<!-- lumyte:example id=steps kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var volume = Signal.Create(2d);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Text(value: $"速度 {volume.Value} 倍", layoutProvider: font),
        Slider(min: 1, max: 5, step: 1, value: volume.Value,
            onChanged: v => volume.Value = v, automationName: "速度",
            width: 240, height: 32)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
example.MovePointer(new(180, 62));
example.Click();
if (example.Snapshot.Revision == 0 || example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected the control to handle the click and render.");
}
```

## 値を確定した回数を数える

つまみを動かさず同じ位置を押して離しても、操作の完了は通知されます。

<!-- lumyte:example id=commit kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var commits = Signal.Create(0);
var current = Signal.Create(0.5);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Slider(width: 220, height: 40, automationName: "強さ", value: current.Value,
            onChanged: v => current.Value = v,
            onCommitted: _ => commits.Value++),
        Text(value: $"値 {current.Value:0.00} ／ 確定 {commits.Value} 回", layoutProvider: font)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
example.MovePointer(new(72, 38));
example.Click();
if (example.Snapshot.Revision == 0 || example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected the control to handle the click and render.");
}
```

## つまみの色を変える

トラックとつまみの明るさに差を付けます。

<!-- lumyte:example id=tint kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var volume = Signal.Create(65d);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Text(value: $"音量 {volume.Value}%", layoutProvider: font),
        Slider(min: 0, max: 100, step: 5, value: volume.Value,
            onChanged: v => volume.Value = v, automationName: "音量",
            thumbColor: new SRgba<float>(1, 0.8f, 0.3f, 1),
        width: 240, height: 32)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
example.MovePointer(new(80, 62));
example.Click();
if (example.Snapshot.Revision == 0 || example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected the control to handle the click and render.");
}
```

## バリエーションを試す

[二つの音量を独立させる](../tutorial/reuse.md) — 通知音と音楽を別々の Signal で保持します。

## 状態とイベント

`onChanged` は受理値が変わったとき、`onCommitted` は操作が終わったときです。書き込みを変更時だけに絞るなら前回の保存値とも比較します。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `min` | 0 | 下限 |
| `max` | 1 | 上限 |
| `step` | 0.01 | 正の刻み幅 |
| `value` | 0 | 現在値 |
| `orientation` | Horizontal | 操作軸 |
| `isReversed` | false | 増加方向を逆にする |
| `onChanged` | null | 値が変化したとき |
| `onCommitted` | null | 操作が完了したとき |

## キーボードとアクセシビリティ

軸方向の矢印キーで一段、Home / End で端へ移動します。値には単位を添えます。

## 注意点

`step` は有限かつ正で、上限は下限以上にします。入力値は採用時に範囲に収まります。

## 関連項目

[RangeSlider](range-slider.md) ／ [NumericBox](numeric-box.md) ／ [ProgressBar](progress-bar.md) ／ [使い方を組み合わせる](../numeric.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の Slider 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.Slider.cs)

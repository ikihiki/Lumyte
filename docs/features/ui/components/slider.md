# UI：スライダー（Slider）

音量などを連続した範囲から選びます。

<!-- lumyte:example id=look-basic kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    Slider(value: 0.65,width: 210,height: 24,automationName: "音量",with: [Align.Center()],style: new Lumyte.UI.Controls.SliderStyle { TrackColor = new SRgba<float>(0.64f, 0.70f, 0.73f, 1), ThumbColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1) }));
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## 位置

`value` でつまみの位置を指定します。

<!-- lumyte:example id=look-value kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    Stack(width: 288, height: 24, orientation: UiOrientation.Horizontal, spacing: 12,
        with: [Align.Center()])[
        Slider(value: 0.15,width: 88,height: 24,automationName: "音量",with: [Align.Center()],style: new Lumyte.UI.Controls.SliderStyle { TrackColor = new SRgba<float>(0.64f, 0.70f, 0.73f, 1), ThumbColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1) }),
        Slider(value: 0.5,width: 88,height: 24,automationName: "音量",with: [Align.Center()],style: new Lumyte.UI.Controls.SliderStyle { TrackColor = new SRgba<float>(0.64f, 0.70f, 0.73f, 1), ThumbColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1) }),
        Slider(value: 0.85,width: 88,height: 24,automationName: "音量",with: [Align.Center()],style: new Lumyte.UI.Controls.SliderStyle { TrackColor = new SRgba<float>(0.64f, 0.70f, 0.73f, 1), ThumbColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1) })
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

`width` でスライダーの長さを変えます。

<!-- lumyte:example id=look-size kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    Stack(width: 304, height: 24, orientation: UiOrientation.Horizontal, spacing: 12,
        with: [Align.Center()])[
        Slider(value: 0.65,width: 48,height: 24,automationName: "音量",with: [Align.Center()],style: new Lumyte.UI.Controls.SliderStyle { TrackColor = new SRgba<float>(0.64f, 0.70f, 0.73f, 1), ThumbColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1) }),
        Slider(value: 0.65,width: 92,height: 24,automationName: "音量",with: [Align.Center()],style: new Lumyte.UI.Controls.SliderStyle { TrackColor = new SRgba<float>(0.64f, 0.70f, 0.73f, 1), ThumbColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1) }),
        Slider(value: 0.65,width: 140,height: 24,automationName: "音量",with: [Align.Center()],style: new Lumyte.UI.Controls.SliderStyle { TrackColor = new SRgba<float>(0.64f, 0.70f, 0.73f, 1), ThumbColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1) })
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

`thumbColor` でつまみの色を変えます。

<!-- lumyte:example id=look-color kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    Stack(width: 288, height: 24, orientation: UiOrientation.Horizontal, spacing: 12,
        with: [Align.Center()])[
        Slider(value: 0.65,width: 88,height: 24,automationName: "音量",with: [Align.Center()],style: new Lumyte.UI.Controls.SliderStyle { TrackColor = new SRgba<float>(0.64f, 0.70f, 0.73f, 1), ThumbColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1) }),
        Slider(value: 0.65,width: 88,height: 24,automationName: "音量",with: [Align.Center()],style: new Lumyte.UI.Controls.SliderStyle { TrackColor = new SRgba<float>(0.64f, 0.70f, 0.73f, 1), ThumbColor = new SRgba<float>(0.17f, 0.39f, 0.79f, 1) }),
        Slider(value: 0.65,width: 88,height: 24,automationName: "音量",with: [Align.Center()],style: new Lumyte.UI.Controls.SliderStyle { TrackColor = new SRgba<float>(0.64f, 0.70f, 0.73f, 1), ThumbColor = new SRgba<float>(0.45f, 0.31f, 0.75f, 1) })
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## 縦向き

`orientation` で操作の向きを変えます。

<!-- lumyte:example id=look-vertical kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    Slider(orientation: UiOrientation.Vertical,value: 0.65,width: 24,height: 112,automationName: "音量",with: [Align.Center()],style: new Lumyte.UI.Controls.SliderStyle { TrackColor = new SRgba<float>(0.64f, 0.70f, 0.73f, 1), ThumbColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1) }));
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## Playground

`step` でつまみの刻み幅を試せます。

## テーマ・スタイルのリファレンス

`SliderStyle.ThemeKey` をThemeまたはUiStyleへ登録できます。個別指定は `style: new SliderStyle { ... }` です。nullのプロパティは継承し、部品の `style:` が最後に重なります。

| プロパティ | 型・制約 | 未指定時の標準解決値 | 役割・適用先 |
| --- | --- | --- | --- |
| `TrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.DisabledSurface` | 通常時のトラック色 |
| `TrackColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `TrackColor` を供給する参照。解決後は同じ制約を適用 |
| `ThumbColor` | `SRgba<float>?`、各成分0〜1 | `Colors.Primary` | 通常時のつまみ色 |
| `ThumbColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `ThumbColor` を供給する参照。解決後は同じ制約を適用 |
| `HoverThumbColor` | `SRgba<float>?`、各成分0〜1 | `Colors.Outline` | ホバー時のつまみ色 |
| `HoverThumbColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `HoverThumbColor` を供給する参照。解決後は同じ制約を適用 |
| `PressedThumbColor` | `SRgba<float>?`、各成分0〜1 | `Colors.Primary` | 押下／ドラッグ時のつまみ色 |
| `PressedThumbColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `PressedThumbColor` を供給する参照。解決後は同じ制約を適用 |
| `DisabledTrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.DisabledSurface` | 無効時のトラック色 |
| `DisabledTrackColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `DisabledTrackColor` を供給する参照。解決後は同じ制約を適用 |
| `DisabledThumbColor` | `SRgba<float>?`、各成分0〜1 | `Colors.OnDisabledSurface` | 無効時のつまみ色 |
| `DisabledThumbColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `DisabledThumbColor` を供給する参照。解決後は同じ制約を適用 |
| `CornerRadius` | `float?`、有限・0以上 | `0` | 標準描画の角丸半径（論理単位） |
| `CornerRadiusToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `CornerRadius` を供給する参照。解決後は同じ制約を適用 |

Track／Thumbテンプレートを指定した部分は利用者の描画が優先されます。値の範囲・刻み・向きはテーマ対象ではありません。

[テーマの定義と優先順位](../styling/theme.md) ／ [部品別対応一覧](../styling/reference.md)

表の値は未指定のまま解決した場合のフォールバックです。Styleオブジェクトの初期値は各項目とも `null`（継承）で、明示した0・透明色は継承ではありません。部品Styleはテーマ → 外側Style → 内側Style → 個別指定の順に重ねます。

同じ項目の固定値とToken参照を同じStyleへ指定した場合は固定値が優先されます。内側Styleの参照は外側の固定値を置き換えます。[トークンの定義と解決](../styling/theme.md#型付きテーマトークン)を参照してください。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `thumbColor` | 白 | つまみの色 |
| `min` | 0 | 下限 |
| `max` | 1 | 上限 |
| `step` | 0.01 | 正の刻み幅 |
| `value` | 0 | 現在値 |
| `orientation` | Horizontal | 操作軸 |
| `isReversed` | false | 増加方向を逆にする |
| `onChanged` | null | 値が変化したとき |
| `onCommitted` | null | [値を確定したとき](../numeric.md#example-commit) |

## キーボードとアクセシビリティ

軸方向の矢印キーで一段、Home / End で端へ移動します。値には単位を添えます。

## 注意点

`step` は有限かつ正で、上限は下限以上にします。入力値は採用時に範囲に収まります。

## 関連部品

[状態とイベント](../concepts/state.md) ／ [操作例](../numeric.md#example-volume) ／ [RangeSlider](range-slider.md) ／ [NumericBox](numeric-box.md) ／ [ProgressBar](progress-bar.md) ／ [使い方を組み合わせる](../numeric.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の Slider 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.Slider.cs)

<!-- docs:guide-examples -->

## 音量を調整する

トラックの位置をクリックします。5ポイント単位で上の数値が変わります。

<!-- lumyte:example id=volume kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;

var volume = Signal.Create(65d);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Text(value: $"音量 {volume.Value}%"),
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

var level = Signal.Create(4d);

return UiPreview.WithText(font =>
    Stack(orientation: UiOrientation.Horizontal, spacing: 16, with: [Padding.All(16)])[
        Slider(orientation: UiOrientation.Vertical, isReversed: true, max: 10,
            step: 1, value: level.Value, onChanged: v => level.Value = v,
            automationName: "明るさ", width: 36, height: 140),
        Text(value: $"明るさ {level.Value}")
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

var volume = Signal.Create(2d);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Text(value: $"速度 {volume.Value} 倍"),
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

var commits = Signal.Create(0);
var current = Signal.Create(0.5);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Slider(width: 220, height: 40, automationName: "強さ", value: current.Value,
            onChanged: v => current.Value = v,
            onCommitted: _ => commits.Value++),
        Text(value: $"値 {current.Value:0.00} ／ 確定 {commits.Value} 回")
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

var volume = Signal.Create(65d);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Text(value: $"音量 {volume.Value}%"),
        Slider(min: 0,max: 100,step: 5,value: volume.Value,            onChanged: v => volume.Value = v,automationName: "音量",        width: 240,height: 32,style: new Lumyte.UI.Controls.SliderStyle { ThumbColor = new SRgba<float>(1, 0.8f, 0.3f, 1) })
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

[二つの音量を独立させる](../tutorial/reuse.md) — 通知音と音楽を別々の Signal で保持します。

`onChanged` は受理値が変わったとき、`onCommitted` は操作が終わったときです。書き込みを変更時だけに絞るなら前回の保存値とも比較します。
